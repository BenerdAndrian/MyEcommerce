using System.Collections.Concurrent;
using System.Text.Json;
using InteractHub.Api.Infrastructure.Redis;

namespace backend.Tests.Fakes;

// Redis giả trong bộ nhớ: serialize JSON giống RedisService (PropertyNameCaseInsensitive) để lỗi
// serialize/deserialize của session/cache vẫn lộ ra như khi chạy thật. Không có TTL.
public sealed class InMemoryRedisService : IRedisService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public ConcurrentDictionary<string, string> Store { get; } = new();

    public Task SetAsync<T>(string key, T value, TimeSpan? expiry = null)
    {
        Store[key] = JsonSerializer.Serialize(value, JsonOptions);
        return Task.CompletedTask;
    }

    public Task<T?> GetAsync<T>(string key) =>
        Task.FromResult(Store.TryGetValue(key, out var json)
            ? JsonSerializer.Deserialize<T>(json, JsonOptions)
            : default);

    public Task<bool> ExistsAsync(string key) => Task.FromResult(Store.ContainsKey(key));

    public Task DeleteAsync(string key)
    {
        Store.TryRemove(key, out _);
        return Task.CompletedTask;
    }

    public Task<bool> ExpireAsync(string key, TimeSpan expiry) => Task.FromResult(Store.ContainsKey(key));
}

// Người dùng hiện tại đổi được giữa các bước (customer → admin) trong cùng 1 test.
public sealed class TestCurrentUser : ICurrentUserService
{
    private int _userId;
    private string _role = "Customer";

    // true = như CurrentUserService khi không có HttpContext (seed lúc khởi động, worker): đọc là ném lỗi
    public bool Anonymous { get; set; }

    public int UserId
    {
        get => Anonymous ? throw new UnauthorizedAccessException("Chưa đăng nhập.") : _userId;
        set => _userId = value;
    }

    // Gán Role = 1 role duy nhất; nhiều role dùng SetRoles / AppHarness.ActAs(userId, roles...)
    public string Role
    {
        get => Anonymous ? throw new UnauthorizedAccessException("Chưa đăng nhập.") : _role;
        set
        {
            _role = value;
            _roles = [value];
        }
    }

    private string[] _roles = ["Customer"];

    public IReadOnlyCollection<string> Roles => Anonymous ? [] : _roles;

    public bool IsInRole(string role) => !Anonymous && _roles.Contains(role);

    public void SetRoles(params string[] roles)
    {
        _roles = roles;
        _role = roles.Length > 0 ? roles[0] : string.Empty;
    }
}

// Nhà vận chuyển giả thay EasyPost (ShippingCode "EasyPost" vì code tra provider theo mã này).
// Không gọi mạng. Rate/label là giá trị test, không phải giá thật. Ghi lại mọi lời gọi để test kiểm tra
// số lần mua label (chống mua trùng).
public sealed class FakeShippingProvider : IShippingProvider
{
    public string ShippingCode => "EasyPost";

    // true = kiểu GHN: tạo đơn lúc mua label theo mã tham chiếu của ta; gửi lại mã đã dùng thì provider
    // trả lại đơn cũ (kể cả đã hủy) thay vì tạo đơn mới (tài liệu GHN Create Order)
    public bool CreatesOrdersAtPurchase { get; set; }

    public bool RequiresPreCreatedShipments => !CreatesOrdersAtPurchase;

    // Mã tham chiếu đã void ở provider
    public HashSet<string> Voided { get; } = [];

    // Rate trả về cho mỗi lần hỏi giá (mỗi parcel/shipment): (service, carrier, rate USD, ngày giao)
    public List<(string Service, string Carrier, decimal Rate, int Days)> RateTemplates { get; set; } =
    [
        ("TestGround", "TestCarrier", 5.00m, 5),
        ("TestExpress", "TestCarrier", 12.00m, 2),
    ];

    public string Currency { get; set; } = "USD";
    // Giá nhãn khi mua (hãng có thể tính khác giá đã báo)
    public decimal LabelRate { get; set; } = 5.00m;
    public Exception? FailRatesWith { get; set; }
    public Exception? FailBuyWith { get; set; }

    // Chạy khi provider "đang mua" (sau khi bán label, trước khi trả response): mô phỏng request thứ 2
    // tới trong lúc request 1 chờ provider, hoặc DB hỏng ngay sau khi provider đã bán.
    public Func<Task>? DuringBuy { get; set; }

    // Chạy khi provider "đang báo giá": mô phỏng việc khác (mở link, IPN) xảy ra trong lúc chờ hãng trả lời
    public Func<Task>? DuringRates { get; set; }

    // Label đã "bán" theo external shipment id (để LookupPurchasedLabelsAsync trả lại khi đối soát)
    public Dictionary<string, ExternalShipment> Sold { get; } = [];

    // true: bán label xong rồi mới ném lỗi (mô phỏng timeout sau khi provider đã tính tiền)
    public bool FailAfterSelling { get; set; }

    public List<CreateShippingRateDto> RateRequests { get; } = [];
    public List<BuyLabelRequest> BuyRequests { get; } = [];
    public List<ShippingPurchaseVoidRequest> VoidRequests { get; } = [];

    private int _sequence;

    public Task<ShippingRateResponse> GetShippingRatesAsync(CreateShippingRateDto request) => Rates(request);

    public Task<ShippingRateResponse> GetMultiParcelShippingRatesAsync(CreateShippingRateDto request) => Rates(request);

    private async Task<ShippingRateResponse> Rates(CreateShippingRateDto request)
    {
        RateRequests.Add(request);
        if (FailRatesWith != null)
            throw FailRatesWith;
        if (DuringRates != null)
            await DuringRates();

        var call = Interlocked.Increment(ref _sequence);
        var parcels = Math.Max(1, request.ParcelSpec?.Count ?? 1);
        return new ShippingRateResponse
        {
            ExternalOrderId = parcels > 1 ? $"order_test_{call}" : null,
            Shipments = Enumerable.Range(0, parcels)
                .Select(i => new ShippingRateShipmentResult { ShipmentId = $"shp_test_{call}_{i}" })
                .ToList(),
            Rates = RateTemplates
                .Select((t, i) => new ShippingRateResultClassified
                {
                    Method = ShippingMethodType.NotClassiFied,
                    RateId = $"rate_test_{call}_{i}",
                    Service = t.Service,
                    Carrier = t.Carrier,
                    Rate = t.Rate,
                    Currency = Currency,
                    DeliveryDays = t.Days
                })
                .ToList()
        };
    }

    public Task<LabelBoughtResult> BuyLabelAsync(BuyLabelRequest request, CancellationToken cancellationToken) => Buy(request);

    public Task<LabelBoughtResult> BuyMultiParcelLabelAsync(BuyLabelRequest request, CancellationToken cancellationToken) => Buy(request);

    private async Task<LabelBoughtResult> Buy(BuyLabelRequest request)
    {
        BuyRequests.Add(request);
        if (FailBuyWith != null && !FailAfterSelling)
            throw FailBuyWith;

        if (CreatesOrdersAtPurchase && request.Parcels.All(p => Sold.ContainsKey(p.ExternalShipmentId)))
            return new LabelBoughtResult { ExternalShipments = request.Parcels.Select(p => Sold[p.ExternalShipmentId]).ToList() };

        var labels = request.Parcels
            .Select(p => new ExternalShipment
            {
                ParcelId = p.ParcelId,
                ExternalShipmentId = p.ExternalShipmentId,
                ExternalRateId = p.ExternalRateId,
                Rate = LabelRate,
                Currency = Currency,
                Carrier = "TestCarrier",
                Service = "TestGround",
                TrackingId = $"trk_test_{p.ParcelId}",
                TrackingCode = $"TESTTRACK{p.ParcelId:D6}{(Sold.Count == 0 ? "" : "-" + Sold.Count)}",
                TrackingUrl = $"https://tracking.invalid/TESTTRACK{p.ParcelId:D6}",
                LabelUrl = $"https://label.invalid/{p.ExternalShipmentId}.png"
            })
            .ToList();

        foreach (var label in labels)
            Sold[label.ExternalShipmentId] = label;

        if (DuringBuy != null)
            await DuringBuy();

        if (FailBuyWith != null)
            throw FailBuyWith;

        return new LabelBoughtResult { ExternalShipments = labels };
    }

    public Task<LabelBoughtResult> LookupPurchasedLabelsAsync(BuyLabelRequest request, CancellationToken cancellationToken)
    {
        LookupRequests.Add(request);
        return Task.FromResult(new LabelBoughtResult
        {
            ExternalShipments = request.Parcels
                .Where(p => Sold.ContainsKey(p.ExternalShipmentId))
                .Select(p => Sold[p.ExternalShipmentId])
                .ToList()
        });
    }

    public List<BuyLabelRequest> LookupRequests { get; } = [];

    public Task<VoidShippingPurchaseResult> VoidMultiShippingPurchaseAsync(ShippingPurchaseVoidRequest request, CancellationToken cancellationToken) => Void(request);

    public Task<VoidShippingPurchaseResult> VoidSingleShippingPurchaseAsync(ShippingPurchaseVoidRequest request, CancellationToken cancellationToken) => Void(request);

    // Hãng từ chối hủy nhãn (quá hạn hủy / đã lấy hàng ở phía hãng): mọi kiện Success = false
    public bool RefuseVoid { get; set; }

    private Task<VoidShippingPurchaseResult> Void(ShippingPurchaseVoidRequest request)
    {
        VoidRequests.Add(request);
        if (RefuseVoid)
            return Task.FromResult(new VoidShippingPurchaseResult
            {
                ExternalOrderId = request.ExternalOrderId,
                ExternalRefunds = request.Parcels
                    .Select(x => new VoidExternalRefund { ParcelId = x.ParcelId, ExternalShipmentId = x.ExternalShipmentId, TrackingCode = x.TrackingCode, Success = false })
                    .ToList()
            });
        foreach (var parcel in request.Parcels)
            Voided.Add(parcel.ExternalShipmentId ?? string.Empty);

        return Task.FromResult(new VoidShippingPurchaseResult
        {
            ExternalOrderId = request.ExternalOrderId,
            ExternalRefunds = request.Parcels
                .Select(x => new VoidExternalRefund
                {
                    ParcelId = x.ParcelId,
                    ExternalShipmentId = x.ExternalShipmentId,
                    TrackingCode = x.TrackingCode,
                    Success = true
                })
                .ToList()
        });
    }
}

// Làm SaveChanges kế tiếp của ứng dụng thất bại (mô phỏng DB lỗi/mất kết nối ngay sau khi provider đã
// bán label). Chỉ áp cho DbContext do harness tạo cho service.
public sealed class FailingSaveInterceptor : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
{
    public bool FailNextSave { get; set; }

    // Chạy một lần ngay trước lần SaveChanges kế tiếp: mô phỏng request khác commit xen vào giữa lúc đọc và lúc ghi
    public Func<Task>? BeforeNextSave { get; set; }

    public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
        Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData,
        Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (BeforeNextSave is { } hook)
        {
            BeforeNextSave = null;
            await hook();
        }

        if (FailNextSave)
        {
            FailNextSave = false;
            throw new Microsoft.EntityFrameworkCore.DbUpdateException("simulated database failure");
        }

        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}

// Chạy một lần ngay trước khi mở transaction kế tiếp (SQLite test dùng một connection: không xen được khi transaction đã mở)
public sealed class TransactionHookInterceptor : Microsoft.EntityFrameworkCore.Diagnostics.DbTransactionInterceptor
{
    public Func<Task>? BeforeNextTransaction { get; set; }

    public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbTransaction>> TransactionStartingAsync(
        System.Data.Common.DbConnection connection,
        Microsoft.EntityFrameworkCore.Diagnostics.TransactionStartingEventData eventData,
        Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbTransaction> result,
        CancellationToken cancellationToken = default)
    {
        if (BeforeNextTransaction is { } hook)
        {
            BeforeNextTransaction = null;
            await hook();
        }

        return result;
    }
}

// Nguồn tracking giả cho provider "EasyPost" của FakeShippingProvider (đối soát tracking định kỳ). Không gọi mạng.
public sealed class FakeTrackingSource : ICarrierTrackingSource
{
    public string ProviderCode => "EasyPost";

    // Mã tracking → trạng thái carrier hiện tại; không có = carrier chưa trả lời được
    public Dictionary<string, ShipmentStatus> Statuses { get; } = [];
    public List<string> Queried { get; } = [];
    public bool Fail { get; set; }

    public Task<CarrierTrackingUpdate?> GetLatestAsync(string trackingNumber, int warehouseId, CancellationToken cancellationToken)
    {
        Queried.Add(trackingNumber);
        if (Fail)
            throw new HttpRequestException("carrier down");

        return Task.FromResult(Statuses.TryGetValue(trackingNumber, out var status)
            ? new CarrierTrackingUpdate { TrackingCode = trackingNumber, Status = status, Description = "fake", OccurredAt = DateTime.UtcNow }
            : null);
    }
}
