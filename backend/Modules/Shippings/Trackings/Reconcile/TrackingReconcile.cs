using ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

// Đối soát tracking định kỳ (dự phòng khi webhook carrier bị mất/trễ): kiện đã có label, chưa ở trạng thái cuối và
// lâu không có cập nhật → hỏi trạng thái hiện tại ở carrier (CHỈ ĐỌC) → áp qua cùng đường với webhook
// (ApplyCarrierTrackingUpdateAsync: bỏ qua trùng lặp / lùi trạng thái). Mặc định BẬT (user 2026-11-02: live P4 GHN staging bỏ sót
// mọi callback của 2 đơn); tắt bằng Tracking:Reconcile:Enabled=false. Provider chưa cấu hình → bỏ qua. Không tạo/hủy đơn ở carrier.
public sealed class TrackingReconcileOptions
{
    public const string SectionName = "Tracking:Reconcile";

    public bool Enabled { get; set; } = true;
    public int IntervalMinutes { get; set; } = 60;
    // Kiện không có sự kiện tracking nào mới hơn ngần này mới được hỏi lại
    public int StaleAfterMinutes { get; set; } = 360;
    public int BatchSize { get; set; } = 50;
}

// Nguồn trạng thái tracking của một provider (chỉ đọc). null = không xác định được lúc này / trạng thái không ánh xạ.
public interface ICarrierTrackingSource
{
    string ProviderCode { get; }

    Task<CarrierTrackingUpdate?> GetLatestAsync(string trackingNumber, int warehouseId, CancellationToken cancellationToken);
}

public sealed class GhnTrackingSource(GhnProvider ghn, StoreDbContext db, ILogger<GhnTrackingSource> logger) : ICarrierTrackingSource
{
    public string ProviderCode => GhnProvider.Code;

    public async Task<CarrierTrackingUpdate?> GetLatestAsync(string trackingNumber, int warehouseId, CancellationToken cancellationToken)
    {
        if (!ghn.IsConfigured)
            return null;

        // Shop GHN của kho (nếu có), không thì shop mặc định GHN:ShopId
        var shopId = await db.Set<WarehouseShippingProvider>()
            .Where(x => x.WarehouseId == warehouseId && x.ShipmentProvider.ShipmentProviderCode == GhnProvider.Code)
            .Select(x => x.ExternalShopId)
            .FirstOrDefaultAsync(cancellationToken);

        var detail = await ghn.GetOrderDetailAsync(trackingNumber, shopId, cancellationToken);
        if (detail?.Status == null)
            return null;

        var status = GhnStatusMapper.Map(detail.Status);
        if (status == null)
            return null;
        if (GhnStatusMapper.NeedsManualHandling(detail.Status))
            logger.LogWarning("GHN: đơn {OrderCode} ở trạng thái {Status}, cần xử lý thủ công.", trackingNumber, detail.Status);

        return GhnStatusMapper.ToUpdate(trackingNumber, detail.Status, status.Value, detail.UpdatedDate);
    }
}

public sealed record TrackingReconcileCandidate(int ParcelProviderId, string TrackingNumber, string ProviderCode, int WarehouseId);

public interface ITrackingReconcileService
{
    // Kiện cần hỏi lại, theo Id tăng dần sau con trỏ (worker xoay vòng để mọi kiện đều tới lượt)
    Task<List<TrackingReconcileCandidate>> GetDueAsync(int afterParcelProviderId, DateTime now, int take, CancellationToken cancellationToken);

    // true = trạng thái kiện đã được cập nhật
    Task<bool> ReconcileAsync(TrackingReconcileCandidate candidate, CancellationToken cancellationToken);
}

public sealed class TrackingReconcileService(
    StoreDbContext db,
    IEnumerable<ICarrierTrackingSource> sources,
    IShipmentTrackingService tracking,
    IOptions<TrackingReconcileOptions> options) : ITrackingReconcileService
{
    // Shipment cũ không lưu provider (trước khi có GHN) = EasyPost
    private const string LegacyProviderCode = "EasyPost";

    private static readonly ParcelStatus[] OpenStatuses =
        [ParcelStatus.LabelPurchased, ParcelStatus.InTransit, ParcelStatus.OutForDelivery, ParcelStatus.DeliveryFailed];

    public async Task<List<TrackingReconcileCandidate>> GetDueAsync(int afterParcelProviderId, DateTime now, int take, CancellationToken cancellationToken)
    {
        var staleBefore = now.AddMinutes(-Math.Max(1, options.Value.StaleAfterMinutes));

        var rows = await db.Set<OrderWarehouseShipmentParcelProvider>()
            .AsNoTracking()
            .Where(x => x.Id > afterParcelProviderId &&
                        x.TrackingNumber != null &&
                        OpenStatuses.Contains(x.Parcel.Status) &&
                        x.Parcel.OrderWarehouseShipment.LabelPurchaseStatus == LabelPurchaseStatus.Purchased &&
                        (x.Parcel.OrderWarehouseShipment.LabelPurchasedAt == null ||
                         x.Parcel.OrderWarehouseShipment.LabelPurchasedAt < staleBefore) &&
                        !db.Set<ShipmentTrackingEvent>().Any(e =>
                            e.OrderWarehouseShipmentId == x.Parcel.OrderWarehouseShipmentId && e.OccuredAt >= staleBefore))
            .OrderBy(x => x.Id)
            .Take(Math.Clamp(take, 1, 500))
            .Select(x => new
            {
                x.Id,
                x.TrackingNumber,
                x.Parcel.OrderWarehouseShipment.ShippingProviderCode,
                x.Parcel.OrderWarehouseShipment.OrderWarehouse.WarehouseId
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(x => new TrackingReconcileCandidate(x.Id, x.TrackingNumber!, x.ShippingProviderCode ?? LegacyProviderCode, x.WarehouseId))
            .ToList();
    }

    public async Task<bool> ReconcileAsync(TrackingReconcileCandidate candidate, CancellationToken cancellationToken)
    {
        var source = sources.FirstOrDefault(x => string.Equals(x.ProviderCode, candidate.ProviderCode, StringComparison.OrdinalIgnoreCase));
        if (source == null)
            return false;

        var update = await source.GetLatestAsync(candidate.TrackingNumber, candidate.WarehouseId, cancellationToken);
        return update != null && await tracking.ApplyCarrierTrackingUpdateAsync(update, cancellationToken);
    }
}

public sealed class TrackingReconcileWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<TrackingReconcileOptions> options,
    TimeProvider timeProvider,
    ILogger<TrackingReconcileWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
            return;

        var cursor = 0;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, settings.IntervalMinutes)));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                cursor = await RunOnceAsync(cursor, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Lỗi khi quét kiện cần đối soát tracking.");
            }
        }
    }

    // Một lượt: lấy tối đa BatchSize kiện sau con trỏ, đối soát từng kiện. Trả con trỏ cho lượt sau
    // (hết danh sách → 0 để quét lại từ đầu). Tách khỏi vòng timer để test được.
    internal async Task<int> RunOnceAsync(int cursor, CancellationToken stoppingToken)
    {
        var batchSize = Math.Max(1, options.Value.BatchSize);
        List<TrackingReconcileCandidate> due;
        using (var scope = scopeFactory.CreateScope())
        {
            due = await scope.ServiceProvider.GetRequiredService<ITrackingReconcileService>()
                .GetDueAsync(cursor, timeProvider.GetUtcNow().UtcDateTime, batchSize, stoppingToken);
        }

        foreach (var candidate in due)
        {
            stoppingToken.ThrowIfCancellationRequested();

            try
            {
                // Mỗi kiện 1 scope: lỗi kiện này (carrier timeout, xung đột) không ảnh hưởng kiện khác
                using var scope = scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<ITrackingReconcileService>()
                    .ReconcileAsync(candidate, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Không đối soát được tracking {TrackingNumber} ({Error}).", candidate.TrackingNumber, ex.GetType().Name);
            }
        }

        return due.Count < batchSize ? 0 : due[^1].ParcelProviderId;
    }
}
