using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

// Adapter GHN (Giao Hàng Nhanh) cho tuyến nội địa Việt Nam, địa chỉ mô hình 2 cấp (tỉnh → phường/xã,
// is_new_*_address = true). Nguồn: https://developer.ghn.vn (đọc 2026-10-14).
//  - Báo giá: POST v2/shipping-order/preview (dry-run của Create Order, không tạo đơn). Mỗi parcel là
//    1 đơn GHN (mỗi kiện có mã vận đơn riêng).
//  - Mua label: POST v2/shipping-order/create với client_order_code = mã tham chiếu parcel do ta sinh;
//    GHN trả lại đơn đã tạo nếu gửi lại cùng mã → retry an toàn, không tạo trùng.
//  - Đối soát: GET v2/shipping-order/detail-by-client-code. Hủy: POST v2/switch-status/cancel.
//  - Trạng thái: GET v2/shipping-order/detail (webhook dùng để xác minh lại trạng thái).
// Token/ShopId không bao giờ được ghi log/exception.
public class GhnProvider : IShippingProvider, ICarrierFailedDeliveryActions
{
    public const string Code = "GHN";

    // Giới hạn của GHN theo tài liệu Create Order (2026-10-14): weight ≤ 50 000 g, mỗi cạnh ≤ 200 cm,
    // insurance_value ≤ 5 000 000 VND. Đây là giới hạn của carrier, không phải giới hạn nội bộ.
    internal const int MaxWeightGrams = 50_000;
    internal const int MaxDimensionCm = 200;
    internal const long MaxInsuranceValue = 5_000_000;

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _httpClient;
    private readonly GhnOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<GhnProvider> _logger;

    public GhnProvider(
        HttpClient httpClient,
        IOptions<GhnOptions> options,
        TimeProvider timeProvider,
        ILogger<GhnProvider> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public string ShippingCode => Code;

    // GHN chỉ giao nội địa Việt Nam
    public bool SupportsRoute(string fromCountryCode, string toCountryCode) =>
        string.Equals(fromCountryCode, "VN", StringComparison.OrdinalIgnoreCase) &&
        string.Equals(toCountryCode, "VN", StringComparison.OrdinalIgnoreCase);

    public bool IsConfigured => _options.IsConfigured;

    // Đơn GHN tạo lúc mua label (không có shipment tạo trước như EasyPost)
    public bool RequiresPreCreatedShipments => false;

    // ---------------------------------------------------------------------------------------------
    // RATES
    // ---------------------------------------------------------------------------------------------

    public Task<ShippingRateResponse> GetShippingRatesAsync(CreateShippingRateDto request) =>
        GetRatesAsync(request, CancellationToken.None);

    public Task<ShippingRateResponse> GetMultiParcelShippingRatesAsync(CreateShippingRateDto request) =>
        GetRatesAsync(request, CancellationToken.None);

    private async Task<ShippingRateResponse> GetRatesAsync(CreateShippingRateDto request, CancellationToken cancellationToken)
    {
        var result = new ShippingRateResponse();

        if (request.ParcelSpec.Count == 0)
            return result;

        // Kiện vượt giới hạn GHN: GHN không nhận → không có rate (không gửi đi để rồi bị từ chối)
        if (request.ParcelSpec.Any(x => !WithinCarrierLimits(x.TotalWeight, x.Length, x.Width, x.Height)))
            return result;

        decimal total = 0m;
        DateTime? latest = null;
        var heavy = false;
        var declaredPerParcel = request.DeclaredValue.HasValue
            ? request.DeclaredValue.Value / request.ParcelSpec.Count
            : 0m;

        // Tên tỉnh/phường đúng danh mục GHN (mô hình 2 cấp)
        var fromAddress = await CanonicalAsync(request.FromAddress, request.ProviderShopId, cancellationToken);
        var toAddress = await CanonicalAsync(request.ToAddress, request.ProviderShopId, cancellationToken);

        foreach (var parcel in request.ParcelSpec)
        {
            var serviceTypeId = ServiceTypeFor(parcel.TotalWeight);
            heavy |= serviceTypeId == 5;

            var body = BuildOrderBody(
                fromAddress,
                toAddress,
                parcel.TotalWeight,
                parcel.Length,
                parcel.Width,
                parcel.Height,
                serviceTypeId,
                // Giá trị bảo hiểm của chính kiện (khách chọn mua) để báo giá = phí GHN thu lúc tạo đơn
                parcel.DeclaredValue ?? declaredPerParcel,
                clientOrderCode: null,
                items: null);

            GhnOrderData data;

            try
            {
                data = await SendAsync<GhnOrderData>(
                    HttpMethod.Post,
                    "v2/shipping-order/preview",
                    body,
                    request.ProviderShopId,
                    cancellationToken);
            }
            catch (GhnApiException ex) when (ex.IsAddressRejected)
            {
                // Lỗi địa chỉ khách sửa được → báo riêng thay vì "không có phương thức vận chuyển"
                throw new ShippingAddressRejectedException("GHN", ex.CodeMessage);
            }

            total += data.TotalFee;

            if (data.ExpectedDeliveryTime is { } expected && (latest == null || expected > latest))
                latest = expected;
        }

        result.Rates.Add(new ShippingRateResultClassified
        {
            RateId = heavy ? "GHN:heavy" : "GHN:standard",
            Method = ShippingMethodType.NotClassiFied,
            Carrier = "GHN",
            // Dịch vụ GHN chọn theo cân nặng (service_type_id 2 / 5 lúc tạo đơn); tên chỉ để hiển thị
            Service = heavy ? "Hàng nặng" : "Hàng nhẹ",
            ServiceCode = heavy ? "heavy" : "standard",
            Rate = total,
            Currency = "VND",
            DeliveryDays = DeliveryDays(latest),
            DeliveryDateGuaranteed = false
        });

        return result;
    }

    // ---------------------------------------------------------------------------------------------
    // LABEL (tạo đơn)
    // ---------------------------------------------------------------------------------------------

    public Task<LabelBoughtResult> BuyLabelAsync(BuyLabelRequest request, CancellationToken cancellationToken) =>
        CreateOrdersAsync(request, cancellationToken);

    public Task<LabelBoughtResult> BuyMultiParcelLabelAsync(BuyLabelRequest request, CancellationToken cancellationToken) =>
        CreateOrdersAsync(request, cancellationToken);

    private async Task<LabelBoughtResult> CreateOrdersAsync(BuyLabelRequest request, CancellationToken cancellationToken)
    {
        var details = request.Details
            ?? throw new InvalidOperationException("GHN cần địa chỉ/kiện/hàng để tạo đơn.");

        var fromAddress = await CanonicalAsync(details.FromAddress, request.ProviderShopId, cancellationToken);
        var toAddress = await CanonicalAsync(details.ToAddress, request.ProviderShopId, cancellationToken);

        var result = new LabelBoughtResult();

        foreach (var parcelRequest in request.Parcels)
        {
            var parcel = details.Parcels.FirstOrDefault(x => x.ParcelId == parcelRequest.ParcelId)
                ?? throw new InvalidOperationException($"Thiếu dữ liệu kiện {parcelRequest.ParcelId}.");

            if (!WithinCarrierLimits(parcel.Weight, parcel.Length, parcel.Width, parcel.Height))
            {
                // Lỗi xác định trước khi gọi GHN: chưa tạo gì
                throw new HttpRequestException(
                    $"Kiện {parcel.ParcelId} vượt giới hạn của GHN.",
                    null,
                    HttpStatusCode.BadRequest);
            }

            var body = BuildOrderBody(
                fromAddress,
                toAddress,
                parcel.Weight,
                parcel.Length,
                parcel.Width,
                parcel.Height,
                ServiceTypeFor(parcel.Weight),
                parcel.DeclaredValue,
                clientOrderCode: parcelRequest.ExternalShipmentId,
                items: parcel.Items,
                codAmount: parcel.CodAmount);

            GhnOrderData data;

            try
            {
                data = await SendAsync<GhnOrderData>(
                    HttpMethod.Post,
                    "v2/shipping-order/create",
                    body,
                    request.ProviderShopId,
                    cancellationToken);
            }
            catch (HttpRequestException) when (result.ExternalShipments.Count > 0)
            {
                // Đã tạo được đơn cho kiện trước: không được coi là "chưa mua" → để đối soát xử lý
                throw new InvalidOperationException(
                    "GHN đã tạo đơn cho một phần kiện; shipment cần đối soát.");
            }

            if (string.IsNullOrWhiteSpace(data.OrderCode))
                throw new InvalidOperationException("GHN không trả mã vận đơn.");

            result.ExternalShipments.Add(ToExternalShipment(parcelRequest, data.OrderCode, data.TotalFee));
        }

        await AttachPrintUrlsAsync(result, request.ProviderShopId, cancellationToken);

        return result;
    }

    // Chỉ đọc: kiện nào đã có đơn GHN theo client_order_code (mã tham chiếu lưu ở bước ý định)
    public async Task<LabelBoughtResult> LookupPurchasedLabelsAsync(BuyLabelRequest request, CancellationToken cancellationToken)
    {
        var result = new LabelBoughtResult();

        foreach (var parcelRequest in request.Parcels)
        {
            var detail = await GetDetailAsync(
                "v2/shipping-order/detail-by-client-code?client_order_code=" + Uri.EscapeDataString(parcelRequest.ExternalShipmentId),
                request.ProviderShopId,
                cancellationToken);

            // Không có / đã hủy: kiện chưa có vận đơn còn hiệu lực
            if (detail == null || string.IsNullOrWhiteSpace(detail.OrderCode) || detail.Status == "cancel")
                continue;

            result.ExternalShipments.Add(ToExternalShipment(parcelRequest, detail.OrderCode, null));
        }

        await AttachPrintUrlsAsync(result, request.ProviderShopId, cancellationToken);

        return result;
    }

    // Trạng thái đơn theo GHN (webhook xác minh lại). null = GHN không có đơn này.
    public async Task<GhnOrderDetail?> GetOrderDetailAsync(string orderCode, string? shopId, CancellationToken cancellationToken) =>
        await GetDetailAsync(
            "v2/shipping-order/detail?order_code=" + Uri.EscapeDataString(orderCode),
            shopId,
            cancellationToken);

    // ---------------------------------------------------------------------------------------------
    // CANCEL
    // ---------------------------------------------------------------------------------------------

    public Task<VoidShippingPurchaseResult> VoidSingleShippingPurchaseAsync(ShippingPurchaseVoidRequest request, CancellationToken cancellationToken) =>
        CancelAsync(request, cancellationToken);

    public Task<VoidShippingPurchaseResult> VoidMultiShippingPurchaseAsync(ShippingPurchaseVoidRequest request, CancellationToken cancellationToken) =>
        CancelAsync(request, cancellationToken);

    // Hủy theo lô (all-or-nothing ở GHN khi có mã lạ). Từng đơn: result=false nếu trạng thái không còn hủy được.
    private async Task<VoidShippingPurchaseResult> CancelAsync(ShippingPurchaseVoidRequest request, CancellationToken cancellationToken)
    {
        var codes = request.Parcels
            .Where(x => !string.IsNullOrWhiteSpace(x.TrackingCode))
            .Select(x => x.TrackingCode!)
            .ToList();

        var result = new VoidShippingPurchaseResult();

        if (codes.Count == 0)
            return result;

        var data = await SendAsync<List<GhnCancelResult>>(
            HttpMethod.Post,
            "v2/switch-status/cancel",
            new { order_codes = codes },
            request.ProviderShopId,
            cancellationToken);

        foreach (var parcel in request.Parcels.Where(x => !string.IsNullOrWhiteSpace(x.TrackingCode)))
        {
            var entry = data.FirstOrDefault(x => x.OrderCode == parcel.TrackingCode);

            result.ExternalRefunds.Add(new VoidExternalRefund
            {
                ParcelId = parcel.ParcelId,
                ExternalShipmentId = parcel.ExternalShipmentId,
                TrackingCode = parcel.TrackingCode,
                Status = entry?.Message,
                Success = entry?.Result == true
            });
        }

        return result;
    }

    // ---------------------------------------------------------------------------------------------
    // GIAO THẤT BẠI (DF1, 2026-11-01): docs Orders → Return (switch-status/return) + giao lại (switch-status/storing).
    // Chỉ chạy được khi đơn GHN ở delivery_fail / storing / waiting_to_return / return; trạng thái khác → result=false từng mã.
    // ---------------------------------------------------------------------------------------------

    public string ProviderCode => Code;

    public Task<IReadOnlyList<CarrierActionResult>> RequestRedeliveryAsync(IReadOnlyList<string> trackingCodes, string? providerShopId, CancellationToken cancellationToken) =>
        SwitchStatusAsync("v2/switch-status/storing", trackingCodes, providerShopId, cancellationToken);

    public Task<IReadOnlyList<CarrierActionResult>> RequestReturnAsync(IReadOnlyList<string> trackingCodes, string? providerShopId, CancellationToken cancellationToken) =>
        SwitchStatusAsync("v2/switch-status/return", trackingCodes, providerShopId, cancellationToken);

    private async Task<IReadOnlyList<CarrierActionResult>> SwitchStatusAsync(string path, IReadOnlyList<string> trackingCodes, string? providerShopId,
        CancellationToken cancellationToken)
    {
        if (trackingCodes.Count == 0)
            return [];
        var data = await SendAsync<List<GhnCancelResult>>(HttpMethod.Post, path, new { order_codes = trackingCodes }, providerShopId, cancellationToken);
        // HTTP 200 kể cả khi mọi mã thất bại: luôn đọc result từng mã; mã GHN không trả về = không chấp nhận
        return trackingCodes
            .Select(code => data.FirstOrDefault(x => x.OrderCode == code) is { } entry
                ? new CarrierActionResult(code, entry.Result, entry.Message)
                : new CarrierActionResult(code, false, "GHN không trả kết quả cho mã này"))
            .ToList();
    }

    // ---------------------------------------------------------------------------------------------
    // HELPERS
    // ---------------------------------------------------------------------------------------------

    internal int ServiceTypeFor(decimal weightGrams) =>
        weightGrams >= _options.HeavyServiceThresholdGrams ? 5 : 2;

    internal static bool WithinCarrierLimits(decimal weight, decimal length, decimal width, decimal height) =>
        weight > 0 && Ceil(weight) <= MaxWeightGrams &&
        Ceil(length) <= MaxDimensionCm && Ceil(width) <= MaxDimensionCm && Ceil(height) <= MaxDimensionCm;

    private static int Ceil(decimal value) => (int)Math.Max(1m, Math.Ceiling(value));

    internal Dictionary<string, object?> BuildOrderBody(
        Address from,
        Address to,
        decimal weight,
        decimal length,
        decimal width,
        decimal height,
        int serviceTypeId,
        decimal declaredValue,
        string? clientOrderCode,
        IReadOnlyCollection<LabelItemDetails>? items,
        decimal codAmount = 0m)
    {
        if (string.IsNullOrWhiteSpace(to.ContactName) || string.IsNullOrWhiteSpace(to.ContactPhone))
            throw new InvalidOperationException("GHN cần tên và số điện thoại người nhận.");

        if (string.IsNullOrWhiteSpace(to.SecondUnitLocation) || string.IsNullOrWhiteSpace(to.FirstUnitLocation))
            throw new InvalidOperationException("GHN cần phường/xã và tỉnh/thành của người nhận.");

        var body = new Dictionary<string, object?>
        {
            // Shop trả phí ship cho GHN (khách đã trả phí ship cho shop lúc checkout)
            ["payment_type_id"] = 1,
            ["required_note"] = _options.RequiredNote,
            ["to_name"] = to.ContactName,
            ["to_phone"] = to.ContactPhone,
            ["to_address"] = FullAddress(to),
            ["to_ward_name"] = to.SecondUnitLocation,
            ["to_province_name"] = to.FirstUnitLocation,
            ["is_new_to_address"] = true,
            ["weight"] = Ceil(weight),
            ["length"] = Ceil(length),
            ["width"] = Ceil(width),
            ["height"] = Ceil(height),
            ["service_type_id"] = serviceTypeId,
            ["insurance_value"] = (long)Math.Min(MaxInsuranceValue, Math.Max(0m, Math.Round(declaredValue, 0))),
            // Tiền GHN thu hộ của kiện này (VND nguyên); 0 = không thu hộ (design/cod.md)
            ["cod_amount"] = (long)Math.Max(0m, Math.Round(codAmount, 0))
        };

        // Luôn gửi địa chỉ kho thật: bỏ trống thì GHN lấy địa chỉ đăng ký của shop (sai điểm lấy hàng khi có
        // nhiều kho; staging còn từ chối FROM_ADDRESS_CONVERT_FAIL) → thiếu thì không báo giá/tạo đơn
        if (string.IsNullOrWhiteSpace(from.SecondUnitLocation) || string.IsNullOrWhiteSpace(from.FirstUnitLocation))
            throw new InvalidOperationException("GHN cần phường/xã và tỉnh/thành của kho gửi.");

        body["from_name"] = from.ContactName;
        body["from_address"] = FullAddress(from);
        body["from_ward_name"] = from.SecondUnitLocation;
        body["from_province_name"] = from.FirstUnitLocation;
        body["is_new_from_address"] = true;

        if (!string.IsNullOrWhiteSpace(from.ContactPhone))
            body["from_phone"] = from.ContactPhone;

        if (clientOrderCode != null)
            body["client_order_code"] = clientOrderCode;

        if (items is { Count: > 0 })
        {
            body["items"] = items.Select(x => new Dictionary<string, object?>
            {
                ["name"] = Truncate(x.Name, 512),
                ["code"] = x.Code,
                ["quantity"] = Math.Max(1, x.Quantity),
                ["price"] = (long)Math.Max(0m, Math.Round(x.UnitPrice, 0))
            }).ToList();
        }
        else
        {
            body["content"] = "Hàng hóa";
        }

        return body;
    }

    // Bảng Provinces lưu tên đầy đủ ("Thành phố Hồ Chí Minh", "Tỉnh Lạng Sơn"); tên chuẩn của GHN (Get Province
    // (New)) không có tiền tố hành chính ("Hồ Chí Minh") và đặt dấu kiểu mới ("Thanh Hóa", không "Thanh Hoá").
    internal static string GhnProvinceName(string name)
    {
        var value = VietnameseText.ModernToneMarks(name.Trim());

        foreach (var prefix in new[] { "Thành phố ", "Tỉnh ", "TP. ", "TP " })
        {
            if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return value[prefix.Length..].Trim();
        }

        return value;
    }

    // ---------------------------------------------------------------------------------------------
    // ĐỊA CHỈ: tên đúng danh mục GHN mô hình 2 cấp (Get Province/Ward (New); tài liệu yêu cầu gửi
    // nguyên văn). Danh mục cache 24h theo BaseUrl. So khớp không phân biệt kiểu đặt dấu cũ/mới và
    // hoa/thường, cả extension_names. Không khớp / không tải được danh mục: gửi tên đã chuẩn hóa.
    // ---------------------------------------------------------------------------------------------

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime LoadedAt, GhnLocationCatalog Catalog)> Catalogs = new();

    internal async Task<Address> CanonicalAsync(Address address, string? shopId, CancellationToken cancellationToken)
    {
        var province = GhnProvinceName(address.FirstUnitLocation ?? string.Empty);
        var ward = GhnWardName(address.SecondUnitLocation ?? string.Empty);

        if (province.Length > 0 && ward.Length > 0)
        {
            try
            {
                var catalog = await GetCatalogAsync(shopId, cancellationToken);

                if (catalog.TryResolve(province, ward, out var ghnProvince, out var ghnWard, out var provinceId))
                {
                    province = ghnProvince;
                    ward = ghnWard ?? await catalog.ResolveWardAsync(provinceId, ward, id => LoadWardsAsync(id, shopId, cancellationToken)) ?? ward;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or JsonException)
            {
                _logger.LogWarning("GHN: không tải được danh mục địa chỉ ({Error}); gửi tên đã chuẩn hóa.", ex.GetType().Name);
            }
        }

        return new Address
        {
            Street = address.Street,
            FirstUnitLocation = province,
            SecondUnitLocation = ward,
            Zip = address.Zip,
            Country = address.Country,
            ContactName = address.ContactName,
            ContactPhone = address.ContactPhone
        };
    }

    private async Task<GhnLocationCatalog> GetCatalogAsync(string? shopId, CancellationToken cancellationToken)
    {
        var key = _options.BaseUrl;
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        if (Catalogs.TryGetValue(key, out var cached) && now - cached.LoadedAt < TimeSpan.FromHours(24))
            return cached.Catalog;

        var provinces = await SendAsync<List<GhnLocation>>(HttpMethod.Get, "v3/master-data/province/all?offset=0&limit=200", null, shopId, cancellationToken);
        var catalog = new GhnLocationCatalog(provinces.Where(x => x.Status == 1).ToList());
        Catalogs[key] = (now, catalog);
        return catalog;
    }

    private Task<List<GhnLocation>> LoadWardsAsync(int provinceId, string? shopId, CancellationToken cancellationToken) =>
        SendAsync<List<GhnLocation>>(
            HttpMethod.Get,
            $"v3/master-data/ward/all-by-province-id?province_id={provinceId}&offset=0&limit=200",
            null,
            shopId,
            cancellationToken);

    // Phường/xã: giữ tiền tố ("Phường Sài Gòn"), chỉ chuẩn hóa dấu kiểu mới ("Phường Yên Hòa")
    internal static string GhnWardName(string name) => VietnameseText.ModernToneMarks(name.Trim());

    private static string FullAddress(Address address) =>
        string.Join(", ", new[] { address.Street, address.SecondUnitLocation, address.FirstUnitLocation }
            .Where(x => !string.IsNullOrWhiteSpace(x)));

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    private int? DeliveryDays(DateTime? expected)
    {
        if (expected == null)
            return null;

        var days = (expected.Value - _timeProvider.GetUtcNow().UtcDateTime).TotalDays;
        return Math.Max(1, (int)Math.Ceiling(days));
    }

    private ExternalShipment ToExternalShipment(ParcelBuyLabelRequest parcelRequest, string orderCode, decimal? fee) =>
        new()
        {
            ParcelId = parcelRequest.ParcelId,
            ExternalShipmentId = parcelRequest.ExternalShipmentId,
            ExternalRateId = parcelRequest.ExternalRateId,
            Rate = fee ?? 0m,
            Currency = "VND",
            TrackingId = orderCode,
            TrackingCode = orderCode,
            Carrier = "GHN",
            Service = parcelRequest.RequestBody?.Service ?? string.Empty,
            CreatedAt = _timeProvider.GetUtcNow().UtcDateTime,
            Status = ShipmentStatus.PickUpScheduled
        };

    // Link in nhãn (token sống ~30 phút theo tài liệu Print Order). Lỗi in nhãn không làm hỏng việc tạo đơn.
    private async Task AttachPrintUrlsAsync(LabelBoughtResult result, string? shopId, CancellationToken cancellationToken)
    {
        if (result.ExternalShipments.Count == 0)
            return;

        try
        {
            var data = await SendAsync<GhnPrintToken>(
                HttpMethod.Post,
                "v2/a5/gen-token",
                new { order_codes = result.ExternalShipments.Select(x => x.TrackingCode).ToList() },
                shopId,
                cancellationToken);

            var root = new Uri(_options.BaseUrl).GetLeftPart(UriPartial.Authority);

            foreach (var shipment in result.ExternalShipments)
                shipment.LabelUrl = $"{root}/a5/public-api/printA5?token={Uri.EscapeDataString(data.Token)}";
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or TaskCanceledException)
        {
            _logger.LogWarning("GHN: không tạo được link in nhãn ({Error}).", ex.GetType().Name);
        }
    }

    private async Task<GhnOrderDetail?> GetDetailAsync(string path, string? shopId, CancellationToken cancellationToken)
    {
        try
        {
            return await SendAsync<GhnOrderDetail>(HttpMethod.Get, path, null, shopId, cancellationToken);
        }
        catch (GhnApiException ex) when (ex.IsNotFound)
        {
            return null;
        }
    }

    // Gửi request có Token/ShopId. Body JSON buffer sẵn (Content-Length). Lỗi:
    //  - HTTP 4xx / code 4xx của GHN → GhnApiException (HttpRequestException, StatusCode 4xx = từ chối rõ ràng)
    //  - 5xx, timeout, response không đọc được → HttpRequestException 5xx / TaskCanceledException (mơ hồ)
    private async Task<T> SendAsync<T>(
        HttpMethod method,
        string path,
        object? body,
        string? shopId,
        CancellationToken cancellationToken)
        where T : class
    {
        if (!_options.IsConfigured)
            throw new InvalidOperationException("GHN chưa được cấu hình.");

        using var message = new HttpRequestMessage(method, path);
        message.Headers.TryAddWithoutValidation("Token", _options.TokenApi);
        message.Headers.TryAddWithoutValidation("ShopId", string.IsNullOrWhiteSpace(shopId) ? _options.ShopId : shopId);

        if (body != null)
            message.Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json");

        using var response = await _httpClient.SendAsync(message, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);

        GhnEnvelope<T>? envelope = null;

        try
        {
            envelope = JsonSerializer.Deserialize<GhnEnvelope<T>>(text);
        }
        catch (JsonException)
        {
            // xử lý bên dưới theo HTTP status
        }

        var status = (int)response.StatusCode;
        var apiCode = envelope?.Code ?? status;

        if (response.IsSuccessStatusCode && apiCode == 200 && envelope?.Data != null)
            return envelope.Data;

        var reason = envelope?.CodeMessage ?? envelope?.Message ?? response.ReasonPhrase ?? "unknown";

        if (status is >= 400 and < 500 || apiCode is >= 400 and < 500)
        {
            _logger.LogWarning("GHN {Path} từ chối: {Code} {Reason}", path.Split('?')[0], apiCode, reason);
            throw new GhnApiException(reason, envelope?.Message, apiCode is >= 400 and < 500 ? apiCode : status);
        }

        _logger.LogWarning("GHN {Path} lỗi: HTTP {Status} {Reason}", path.Split('?')[0], status, reason);
        throw new HttpRequestException($"GHN lỗi ({status}).", null, HttpStatusCode.ServiceUnavailable);
    }
}

// Lỗi xác định từ GHN (validation, không tìm thấy đơn, sai shop...). Message không chứa token/shop.
public class GhnApiException : HttpRequestException
{
    public GhnApiException(string codeMessage, string? message, int statusCode)
        : base($"GHN: {codeMessage}", null, (HttpStatusCode)statusCode)
    {
        CodeMessage = codeMessage;
        ApiMessage = message;
    }

    public string CodeMessage { get; }
    public string? ApiMessage { get; }

    // GHN đối chiếu tên đường với phường/xã (mô hình 2 cấp từ 07/2025): sai → TO_ADDRESS_CONFLICT (staging, s13)
    private static readonly HashSet<string> AddressRejectionCodes = ["TO_ADDRESS_CONFLICT"];

    public bool IsAddressRejected => AddressRejectionCodes.Contains(CodeMessage);

    public bool IsNotFound =>
        CodeMessage == "ORDER_NOT_FOUND" ||
        (ApiMessage?.Contains("không tồn tại", StringComparison.OrdinalIgnoreCase) ?? false);
}

public class GhnEnvelope<T> where T : class
{
    [JsonPropertyName("code")] public int Code { get; set; }
    [JsonPropertyName("message")] public string? Message { get; set; }
    [JsonPropertyName("code_message")] public string? CodeMessage { get; set; }
    [JsonPropertyName("data")] public T? Data { get; set; }
}

public class GhnOrderData
{
    [JsonPropertyName("order_code")] public string? OrderCode { get; set; }
    [JsonPropertyName("total_fee")] public decimal TotalFee { get; set; }
    [JsonPropertyName("expected_delivery_time")] public DateTime? ExpectedDeliveryTime { get; set; }
}

public class GhnOrderDetail
{
    [JsonPropertyName("order_code")] public string? OrderCode { get; set; }
    [JsonPropertyName("client_order_code")] public string? ClientOrderCode { get; set; }
    [JsonPropertyName("status")] public string? Status { get; set; }
    [JsonPropertyName("shop_id")] public long ShopId { get; set; }
    [JsonPropertyName("updated_date")] public DateTime? UpdatedDate { get; set; }
    // Thu hộ (COD): số tiền, đã thu / đã chuyển về shop + ngày (null hoặc 0001-01-01 = chưa)
    [JsonPropertyName("cod_amount")] public decimal CodAmount { get; set; }
    [JsonPropertyName("is_cod_collected")] public bool IsCodCollected { get; set; }
    [JsonPropertyName("cod_collect_date")] public DateTime? CodCollectDate { get; set; }
    [JsonPropertyName("is_cod_transferred")] public bool IsCodTransferred { get; set; }
    [JsonPropertyName("cod_transfer_date")] public DateTime? CodTransferDate { get; set; }
}

public class GhnCancelResult
{
    [JsonPropertyName("order_code")] public string? OrderCode { get; set; }
    [JsonPropertyName("result")] public bool Result { get; set; }
    [JsonPropertyName("message")] public string? Message { get; set; }
}

public class GhnPrintToken
{
    [JsonPropertyName("token")] public string Token { get; set; } = string.Empty;
}

public class GhnLocation
{
    [JsonPropertyName("_id")] public int Id { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("extension_names")] public List<string>? ExtensionNames { get; set; }
    [JsonPropertyName("status")] public int Status { get; set; }
}

// Danh mục tỉnh (nạp 1 lần) + phường theo tỉnh (nạp khi cần), so khớp theo khóa không phân biệt
// kiểu đặt dấu và hoa/thường. Trả về đúng tên GHN để gửi nguyên văn.
public class GhnLocationCatalog
{
    private readonly List<GhnLocation> _provinces;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, List<GhnLocation>> _wards = new();

    public GhnLocationCatalog(List<GhnLocation> provinces)
    {
        _provinces = provinces;
    }

    internal static string Key(string value) =>
        VietnameseText.ModernToneMarks(value.Trim()).ToLowerInvariant();

    private static bool Matches(GhnLocation location, string key) =>
        Key(location.Name) == key || (location.ExtensionNames?.Any(x => Key(x) == key) ?? false);

    public bool TryResolve(string province, string ward, out string ghnProvince, out string? ghnWard, out int provinceId)
    {
        var key = Key(province);
        var match = _provinces.FirstOrDefault(x => Matches(x, key));

        ghnProvince = match?.Name ?? province;
        provinceId = match?.Id ?? 0;
        ghnWard = null;

        if (match != null && _wards.TryGetValue(match.Id, out var wards))
            ghnWard = wards.FirstOrDefault(x => Matches(x, Key(ward)))?.Name;

        return match != null;
    }

    public async Task<string?> ResolveWardAsync(int provinceId, string ward, Func<int, Task<List<GhnLocation>>> load)
    {
        if (!_wards.TryGetValue(provinceId, out var wards))
        {
            wards = (await load(provinceId)).Where(x => x.Status == 1).ToList();
            _wards[provinceId] = wards;
        }

        var key = Key(ward);
        return wards.FirstOrDefault(x => Matches(x, key))?.Name;
    }
}
