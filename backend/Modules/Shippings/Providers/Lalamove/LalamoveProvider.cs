using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

// Adapter Lalamove v3 (giao nhanh nội thành bằng tài xế; Việt Nam: Hà Nội, TP.HCM và vùng lân cận). Nguồn: developers.lalamove.com
// + tài liệu webhook (đọc 2026-11-09). Khác hãng giao kiện (GHN):
//  - Một chuyến xe chở cả lô: chỉ nhận lô MỘT kiện (pipeline tracking dùng 1 mã vận đơn / kiện). Lô nhiều kiện → không có rate.
//  - Bắt buộc tọa độ điểm lấy / giao (Address.Latitude/Longitude) + số điện thoại E.164; thiếu → không có rate.
//  - Báo giá (quotation) sống 5 phút: lúc mua nhãn luôn báo giá lại rồi đặt đơn ngay; RateId = loại xe (ổn định giữa các lần).
//  - Không có khóa chống tạo trùng và không tra được đơn theo mã của mình → đối soát (LookupPurchasedLabelsAsync) từ chối,
//    shipment giữ PurchaseInProgress chờ người kiểm Partner Portal (metadata.reference). Không bao giờ "chưa mua" giả → mua trùng.
//  - Không có nhãn in (LabelUrl rỗng), link theo dõi = shareLink. Chưa hỗ trợ thu hộ (COD) qua Lalamove.
// Khóa / chữ ký không bao giờ được ghi log / exception.
public class LalamoveProvider : IShippingProvider
{
    public const string Code = "Lalamove";
    private const string Carrier = "Lalamove";

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly ConcurrentDictionary<string, (DateTime LoadedAt, List<LalamoveCity> Cities)> CitiesCache = new();

    private readonly HttpClient _httpClient;
    private readonly LalamoveOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<LalamoveProvider> _logger;

    public LalamoveProvider(HttpClient httpClient, IOptions<LalamoveOptions> options, TimeProvider timeProvider, ILogger<LalamoveProvider> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public string ShippingCode => Code;

    // Chỉ trong thị trường đã cấu hình (một khóa Lalamove = một Market)
    public bool SupportsRoute(string fromCountryCode, string toCountryCode) =>
        string.Equals(fromCountryCode, _options.Market, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(toCountryCode, _options.Market, StringComparison.OrdinalIgnoreCase);

    public bool IsConfigured => _options.IsConfigured;

    public bool RequiresPreCreatedShipments => false;

    // ---------------------------------------------------------------------------------------------
    // RATES
    // ---------------------------------------------------------------------------------------------

    public Task<ShippingRateResponse> GetShippingRatesAsync(CreateShippingRateDto request) => GetRatesAsync(request, CancellationToken.None);

    public Task<ShippingRateResponse> GetMultiParcelShippingRatesAsync(CreateShippingRateDto request) => GetRatesAsync(request, CancellationToken.None);

    private async Task<ShippingRateResponse> GetRatesAsync(CreateShippingRateDto request, CancellationToken cancellationToken)
    {
        var result = new ShippingRateResponse();

        if (request.ParcelSpec.Count != 1 || !HasCoordinates(request.FromAddress) || !HasCoordinates(request.ToAddress))
            return result;

        var parcel = request.ParcelSpec[0];
        var service = await PickServiceAsync(parcel.TotalWeight, parcel.Length, parcel.Width, parcel.Height, cancellationToken);
        if (service == null)
            return result;

        LalamoveQuotation quotation;
        try
        {
            quotation = await QuoteAsync(service.Key, request.FromAddress, request.ToAddress, cancellationToken);
        }
        catch (LalamoveApiException ex) when (ex.IsOutOfService)
        {
            // Ngoài vùng phục vụ / thành phố không có loại xe này: không có rate (không phải lỗi)
            return result;
        }

        if (ParseAmount(quotation.PriceBreakdown?.Total) is not { } total)
            return result;

        result.Rates.Add(new ShippingRateResultClassified
        {
            RateId = service.Key,
            Method = ShippingMethodType.NotClassiFied,
            Carrier = Carrier,
            Service = string.IsNullOrWhiteSpace(service.Description) ? service.Key : service.Description,
            ServiceCode = service.Key,
            Rate = total,
            Currency = quotation.PriceBreakdown?.Currency ?? "VND",
            // Giao ngay trong ngày
            DeliveryDays = 1,
            DeliveryDateGuaranteed = false
        });

        return result;
    }

    // ---------------------------------------------------------------------------------------------
    // ĐẶT ĐƠN (mua "nhãn")
    // ---------------------------------------------------------------------------------------------

    public Task<LabelBoughtResult> BuyLabelAsync(BuyLabelRequest request, CancellationToken cancellationToken) => PlaceOrderAsync(request, cancellationToken);

    public Task<LabelBoughtResult> BuyMultiParcelLabelAsync(BuyLabelRequest request, CancellationToken cancellationToken) => PlaceOrderAsync(request, cancellationToken);

    private async Task<LabelBoughtResult> PlaceOrderAsync(BuyLabelRequest request, CancellationToken cancellationToken)
    {
        var details = request.Details
            ?? throw new InvalidOperationException("Lalamove cần địa chỉ / kiện để đặt đơn.");

        // Lỗi xác định trước khi gọi Lalamove (HTTP 400 = từ chối rõ ràng, chưa tạo gì)
        if (request.Parcels.Count != 1)
            throw Refused("Lalamove chỉ nhận lô một kiện (một chuyến xe).");
        if (!HasCoordinates(details.FromAddress) || !HasCoordinates(details.ToAddress))
            throw Refused("Thiếu tọa độ điểm lấy / giao hàng cho Lalamove.");

        var senderPhone = E164(details.FromAddress.ContactPhone)
            ?? throw Refused("Kho chưa có số điện thoại hợp lệ (Lalamove gọi cho người gửi).");
        var recipientPhone = E164(details.ToAddress.ContactPhone)
            ?? throw Refused("Người nhận chưa có số điện thoại hợp lệ.");

        var parcelRequest = request.Parcels[0];
        var serviceKey = string.IsNullOrWhiteSpace(parcelRequest.ExternalRateId)
            ? parcelRequest.RequestBody?.Service
            : parcelRequest.ExternalRateId;
        if (string.IsNullOrWhiteSpace(serviceKey))
            throw Refused("Thiếu loại xe Lalamove đã chọn.");

        // Báo giá chỉ sống 5 phút: báo lại ngay trước khi đặt đơn
        var quotation = await QuoteAsync(serviceKey, details.FromAddress, details.ToAddress, cancellationToken);
        if (quotation.Stops.Count < 2 || quotation.Stops.Any(x => string.IsNullOrWhiteSpace(x.StopId)))
            throw new InvalidOperationException("Lalamove không trả mã điểm dừng của báo giá.");

        var order = await SendAsync<LalamoveOrder>(HttpMethod.Post, "/v3/orders", new
        {
            quotationId = quotation.QuotationId,
            sender = new { stopId = quotation.Stops[0].StopId, name = Name(details.FromAddress.ContactName, "Kho hàng"), phone = senderPhone },
            recipients = new[]
            {
                new { stopId = quotation.Stops[1].StopId, name = Name(details.ToAddress.ContactName, "Người nhận"), phone = recipientPhone }
            },
            isPODEnabled = _options.ProofOfDelivery,
            // Mã tham chiếu của kiện (ý định đã lưu): để người đối soát tìm đơn trên Partner Portal
            metadata = new Dictionary<string, string> { ["reference"] = parcelRequest.ExternalShipmentId }
        }, cancellationToken);

        if (order == null || string.IsNullOrWhiteSpace(order.OrderId))
            throw new InvalidOperationException("Lalamove không trả mã đơn.");

        var price = order.PriceBreakdown ?? quotation.PriceBreakdown;

        return new LabelBoughtResult
        {
            ExternalShipments =
            [
                new ExternalShipment
                {
                    ParcelId = parcelRequest.ParcelId,
                    ExternalShipmentId = parcelRequest.ExternalShipmentId,
                    ExternalRateId = serviceKey,
                    Rate = ParseAmount(price?.Total) ?? 0m,
                    Currency = price?.Currency ?? "VND",
                    TrackingId = order.OrderId,
                    TrackingCode = order.OrderId,
                    TrackingUrl = order.ShareLink ?? string.Empty,
                    Carrier = Carrier,
                    Service = serviceKey,
                    DeliveryDays = 1,
                    // Giao bằng tài xế: không có nhãn in
                    LabelUrl = string.Empty,
                    CreatedAt = _timeProvider.GetUtcNow().UtcDateTime,
                    Status = ShipmentStatus.PickUpScheduled
                }
            ]
        };
    }

    // Lalamove không có khóa chống trùng và không tra đơn theo mã của mình: không thể khẳng định "chưa mua".
    // Từ chối để shipment giữ PurchaseInProgress (fail closed) thay vì trả quyền mua lại → có thể đặt hai xe.
    public Task<LabelBoughtResult> LookupPurchasedLabelsAsync(BuyLabelRequest request, CancellationToken cancellationToken) =>
        throw new ConflictException(
            "Lalamove không tra được đơn theo mã tham chiếu của hệ thống. Kiểm tra đơn trên Lalamove Partner Portal (metadata.reference = " +
            string.Join(", ", request.Parcels.Select(x => x.ExternalShipmentId)) + ") rồi xử lý thủ công.");

    // Chi tiết đơn (webhook xác minh lại, đối soát tracking). null = không có đơn.
    public async Task<LalamoveOrder?> GetOrderAsync(string orderId, CancellationToken cancellationToken)
    {
        try
        {
            return await SendAsync<LalamoveOrder>(HttpMethod.Get, "/v3/orders/" + Uri.EscapeDataString(orderId), null, cancellationToken);
        }
        catch (LalamoveApiException ex) when (ex.IsNotFound)
        {
            return null;
        }
    }

    // ---------------------------------------------------------------------------------------------
    // HỦY: chỉ khi đang tìm tài xế, hoặc tài xế nhận chưa quá 5 phút (409 ERR_CANCELLATION_FORBIDDEN = không hủy được)
    // ---------------------------------------------------------------------------------------------

    public Task<VoidShippingPurchaseResult> VoidSingleShippingPurchaseAsync(ShippingPurchaseVoidRequest request, CancellationToken cancellationToken) =>
        CancelAsync(request, cancellationToken);

    public Task<VoidShippingPurchaseResult> VoidMultiShippingPurchaseAsync(ShippingPurchaseVoidRequest request, CancellationToken cancellationToken) =>
        CancelAsync(request, cancellationToken);

    private async Task<VoidShippingPurchaseResult> CancelAsync(ShippingPurchaseVoidRequest request, CancellationToken cancellationToken)
    {
        var result = new VoidShippingPurchaseResult { ExternalOrderId = request.ExternalOrderId };

        foreach (var parcel in request.Parcels.Where(x => !string.IsNullOrWhiteSpace(x.TrackingCode)))
        {
            string? refusal = null;
            try
            {
                await SendAsync<LalamoveOrder>(HttpMethod.Delete, "/v3/orders/" + Uri.EscapeDataString(parcel.TrackingCode!), null, cancellationToken);
            }
            catch (LalamoveApiException ex)
            {
                refusal = ex.Code;
            }

            result.ExternalRefunds.Add(new VoidExternalRefund
            {
                ParcelId = parcel.ParcelId,
                ExternalShipmentId = parcel.ExternalShipmentId,
                TrackingCode = parcel.TrackingCode,
                Status = refusal,
                Success = refusal == null
            });
        }

        return result;
    }

    // ---------------------------------------------------------------------------------------------
    // DÙNG CHUNG
    // ---------------------------------------------------------------------------------------------

    private async Task<LalamoveQuotation> QuoteAsync(string serviceKey, Address from, Address to, CancellationToken cancellationToken) =>
        await SendAsync<LalamoveQuotation>(HttpMethod.Post, "/v3/quotations", new
        {
            serviceType = serviceKey,
            language = _options.Language,
            stops = new[] { Stop(from), Stop(to) }
        }, cancellationToken)
        ?? throw new InvalidOperationException("Lalamove không trả báo giá.");

    private static object Stop(Address address) => new
    {
        coordinates = new
        {
            lat = address.Latitude!.Value.ToString("0.###############", CultureInfo.InvariantCulture),
            lng = address.Longitude!.Value.ToString("0.###############", CultureInfo.InvariantCulture)
        },
        address = FullAddress(address)
    };

    // Loại xe nhỏ nhất chở được kiện (tải trọng + kích thước theo danh mục GET /v3/cities của Market). Cùng một loại xe ở nhiều
    // thành phố: lấy giới hạn nhỏ nhất (thận trọng). null = không loại nào chở được / danh mục chưa có.
    internal async Task<LalamoveService?> PickServiceAsync(decimal weightGrams, decimal lengthCm, decimal widthCm, decimal heightCm,
        CancellationToken cancellationToken)
    {
        var cities = await GetCitiesAsync(cancellationToken);
        var parcelDims = new[] { lengthCm, widthCm, heightCm }.OrderByDescending(x => x).ToArray();

        return cities
            .SelectMany(x => x.Services)
            .Where(x => !string.IsNullOrWhiteSpace(x.Key))
            .GroupBy(x => x.Key)
            .Select(g => new { Service = g.First(), LoadKg = g.Min(x => Kilograms(x.Load)), DimsCm = g.Select(DimensionsCm).MinBy(x => x?.Sum() ?? decimal.MaxValue) })
            .Where(x => x.LoadKg is { } load && weightGrams / 1000m <= load)
            .Where(x => x.DimsCm == null || x.DimsCm.Zip(parcelDims).All(p => p.Second <= p.First))
            // Cùng tải trọng (VAN / LD_VAN_500...): khoang nhỏ hơn trước, rồi theo mã để kết quả ổn định giữa các lần báo giá
            .OrderBy(x => x.LoadKg)
            .ThenBy(x => x.DimsCm?.Aggregate(1m, (a, b) => a * b) ?? decimal.MaxValue)
            .ThenBy(x => x.Service.Key, StringComparer.Ordinal)
            .Select(x => x.Service)
            .FirstOrDefault();
    }

    internal async Task<List<LalamoveCity>> GetCitiesAsync(CancellationToken cancellationToken)
    {
        var key = $"{_options.BaseUrl}|{_options.Market}";
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        if (CitiesCache.TryGetValue(key, out var cached) && cached.LoadedAt > now.AddHours(-Math.Max(1, _options.CitiesCacheHours)))
            return cached.Cities;

        var cities = await SendAsync<List<LalamoveCity>>(HttpMethod.Get, "/v3/cities", null, cancellationToken) ?? [];
        CitiesCache[key] = (now, cities);
        return cities;
    }

    private static decimal? Kilograms(LalamoveMeasure? measure) =>
        ParseAmount(measure?.Value) is not { } value ? null
        : (measure!.Unit ?? "kg").ToLowerInvariant() switch { "kg" => value, "g" => value / 1000m, "lb" => value * 0.45359237m, _ => null };

    // Kích thước khoang xe (cm, giảm dần) để so với kiện đã xoay; null = danh mục không ghi
    private static decimal[]? DimensionsCm(LalamoveService service)
    {
        var d = service.Dimensions;
        var values = new[] { d?.Length, d?.Width, d?.Height }.Select(Centimetres).ToArray();
        return values.Any(x => x == null) ? null : values.Select(x => x!.Value).OrderByDescending(x => x).ToArray();
    }

    private static decimal? Centimetres(LalamoveMeasure? measure) =>
        ParseAmount(measure?.Value) is not { } value ? null
        : (measure!.Unit ?? "m").ToLowerInvariant() switch { "m" => value * 100m, "cm" => value, "mm" => value / 10m, "in" => value * 2.54m, "ft" => value * 30.48m, _ => null };

    internal static decimal? ParseAmount(string? value) =>
        decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) ? amount : null;

    private static bool HasCoordinates(Address address) => address.Latitude.HasValue && address.Longitude.HasValue;

    private static string FullAddress(Address address) =>
        string.Join(", ", new[] { address.Street, address.SecondUnitLocation, address.FirstUnitLocation }
            .Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()));

    private static string Name(string? name, string fallback) => string.IsNullOrWhiteSpace(name) ? fallback : name.Trim();

    // Số điện thoại E.164 (Lalamove bắt buộc). VN: 0xxxxxxxxx → +84xxxxxxxxx. null = không hợp lệ
    internal string? E164(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return null;
        var trimmed = phone.Trim();
        var digits = new string(trimmed.Where(char.IsDigit).ToArray());
        if (digits.Length == 0)
            return null;

        var e164 = trimmed.StartsWith('+') ? "+" + digits
            : _options.Market.Equals("VN", StringComparison.OrdinalIgnoreCase) && digits.StartsWith('0') ? "+84" + digits[1..]
            : _options.Market.Equals("VN", StringComparison.OrdinalIgnoreCase) && digits.StartsWith("84") ? "+" + digits
            : null;

        return e164 is { Length: >= 9 and <= 16 } ? e164 : null;
    }

    private static HttpRequestException Refused(string message) => new(message, null, HttpStatusCode.BadRequest);

    // Gửi request có chữ ký. Lỗi:
    //  - HTTP 4xx → LalamoveApiException (HttpRequestException, StatusCode 4xx = từ chối rõ ràng)
    //  - 5xx, timeout, response không đọc được → HttpRequestException 503 / TaskCanceledException (mơ hồ: đối soát)
    private async Task<T?> SendAsync<T>(HttpMethod method, string path, object? data, CancellationToken cancellationToken) where T : class
    {
        if (!_options.IsConfigured)
            throw new InvalidOperationException("Lalamove chưa được cấu hình.");

        var body = data == null ? string.Empty : JsonSerializer.Serialize(new { data }, Json);
        var timestamp = _timeProvider.GetUtcNow().ToUnixTimeMilliseconds();
        var signature = LalamoveSignature.Sign(_options.ApiSecret, timestamp, method.Method, path, body);

        using var message = new HttpRequestMessage(method, path.TrimStart('/'));
        message.Headers.TryAddWithoutValidation("Authorization", LalamoveSignature.AuthorizationHeader(_options.ApiKey, timestamp, signature));
        message.Headers.TryAddWithoutValidation("Market", _options.Market);
        message.Headers.TryAddWithoutValidation("Request-ID", Guid.NewGuid().ToString());
        if (data != null)
            message.Content = new StringContent(body, Encoding.UTF8, "application/json");

        using var response = await _httpClient.SendAsync(message, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        var status = (int)response.StatusCode;

        if (response.IsSuccessStatusCode)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;
            try
            {
                return JsonSerializer.Deserialize<LalamoveEnvelope<T>>(text)?.Data;
            }
            catch (JsonException)
            {
                _logger.LogWarning("Lalamove {Path}: phản hồi không đọc được.", PathForLog(path));
                throw new HttpRequestException("Lalamove trả dữ liệu không đọc được.", null, HttpStatusCode.ServiceUnavailable);
            }
        }

        var code = ErrorCode(text) ?? response.ReasonPhrase ?? "unknown";
        if (status is >= 400 and < 500)
        {
            _logger.LogWarning("Lalamove {Path} từ chối: {Status} {Code}", PathForLog(path), status, code);
            throw new LalamoveApiException(code, status);
        }

        _logger.LogWarning("Lalamove {Path} lỗi: HTTP {Status} {Code}", PathForLog(path), status, code);
        throw new HttpRequestException($"Lalamove lỗi ({status}).", null, HttpStatusCode.ServiceUnavailable);
    }

    // Không ghi mã đơn vào log đường dẫn chung (đủ để biết endpoint nào)
    private static string PathForLog(string path) => path.StartsWith("/v3/orders/") ? "/v3/orders/{id}" : path;

    // Hai dạng lỗi: {"message":"ERR_..."} hoặc {"errors":[{"id":"ERR_..."}]} (đôi khi "errors" là object)
    internal static string? ErrorCode(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return null;
            if (root.TryGetProperty("errors", out var errors))
            {
                var first = errors.ValueKind == JsonValueKind.Array ? errors.EnumerateArray().FirstOrDefault() : errors;
                if (first.ValueKind == JsonValueKind.Object && first.TryGetProperty("id", out var id))
                    return id.GetString();
            }
            return root.TryGetProperty("message", out var message) ? message.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
