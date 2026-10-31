using ef;
using Microsoft.EntityFrameworkCore;

// Cảnh báo trễ lấy hàng (user 2026-10-31): label đã mua quá `Shipping.PickupDelayAlertHours` giờ mà còn kiện chưa được hãng lấy
// → báo nhân viên kho của kho đó + Admin, một lần cho mỗi lần mua label. Hàng trả của khách (ReturnShipment) có hạn bàn giao riêng.
// Điều kiện "quá hạn" nằm trong truy vấn CheckAsync (một nơi): label Purchased, mua trước mốc, còn kiện LabelPurchased, chưa báo cho lần mua này.

public interface IShipmentPickupDelayService
{
    // Worker: báo các shipment quá hạn lấy hàng → số shipment vừa báo
    Task<int> CheckAsync(CancellationToken ct = default);
}

public sealed class ShipmentPickupDelayService(StoreDbContext db, IBusinessSettingsService settings, IDomainEventOutbox outbox, TimeProvider time)
    : IShipmentPickupDelayService
{
    private const int BatchSize = 200;

    public async Task<int> CheckAsync(CancellationToken ct = default)
    {
        var hours = await settings.GetIntAsync(BusinessSettingKeys.ShippingPickupDelayAlertHours, ct);
        if (hours <= 0)
            return 0;

        var now = time.GetUtcNow().UtcDateTime;
        var cutoff = now.AddHours(-hours);
        var due = await db.Set<OrderWarehouseShipment>().AsNoTracking()
            .Where(x => x.LabelPurchaseStatus == LabelPurchaseStatus.Purchased && x.LabelPurchasedAt != null && x.LabelPurchasedAt <= cutoff &&
                        x.ShippingType != ShippingType.ReturnShipment && x.Status != OrderWarehouseShipmentStatus.Cancelled &&
                        x.Parcels.Any(p => p.Status == ParcelStatus.LabelPurchased) &&
                        (x.PickupDelayAlertedAt == null || x.PickupDelayAlertedAt < x.LabelPurchasedAt))
            .OrderBy(x => x.LabelPurchasedAt)
            .Take(BatchSize)
            .Select(x => new { x.Id, x.LabelPurchasedAt, x.TrackingCode, x.OrderWarehouse.OrderId, x.OrderWarehouse.WarehouseId })
            .ToListAsync(ct);

        var alerted = 0;
        foreach (var s in due)
        {
            // ⚙️ Giành quyền báo bằng cập nhật có điều kiện (cùng mốc mua label) trong cùng transaction với sự kiện outbox:
            // hai instance / hai lượt chồng nhau → chỉ một bên báo; lỗi giữa chừng → không đánh dấu, lượt sau báo lại
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var claimed = await db.Set<OrderWarehouseShipment>()
                .Where(x => x.Id == s.Id && x.LabelPurchasedAt == s.LabelPurchasedAt &&
                            (x.PickupDelayAlertedAt == null || x.PickupDelayAlertedAt < x.LabelPurchasedAt))
                .ExecuteUpdateAsync(x => x.SetProperty(e => e.PickupDelayAlertedAt, now), ct);
            if (claimed != 1)
                continue;
            outbox.Add(new ShipmentPickupDelayed(s.OrderId, s.Id, s.WarehouseId, s.TrackingCode, s.LabelPurchasedAt!.Value, hours));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            alerted++;
        }
        return alerted;
    }
}

public sealed class ShipmentPickupDelayWorker(IServiceScopeFactory scopes, ILogger<ShipmentPickupDelayWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var count = await scope.ServiceProvider.GetRequiredService<IShipmentPickupDelayService>().CheckAsync(stoppingToken);
                if (count > 0)
                    logger.LogInformation("Trễ lấy hàng: báo {Count} shipment.", count);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Kiểm trễ lấy hàng thất bại.");
            }
        }
    }
}
