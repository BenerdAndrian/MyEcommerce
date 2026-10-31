using ef;
using Microsoft.EntityFrameworkCore;

// DF6 (design/failed-delivery.md): shipment có kiện giao thất bại quá `Shipping.FailedDeliveryReminderHours` giờ (tính từ sự kiện
// giao thất bại của hãng) mà chưa ai yêu cầu giao lại / cho hoàn / nhận hàng hoàn → nhắc kho + Admin, một lần mỗi shipment.
public interface IFailedDeliveryReminderService
{
    Task<int> CheckAsync(CancellationToken ct = default);
}

public sealed class FailedDeliveryReminderService(StoreDbContext db, IBusinessSettingsService settings, IDomainEventOutbox outbox, TimeProvider time)
    : IFailedDeliveryReminderService
{
    private const int BatchSize = 200;

    public async Task<int> CheckAsync(CancellationToken ct = default)
    {
        var hours = await settings.GetIntAsync(BusinessSettingKeys.ShippingFailedDeliveryReminderHours, ct);
        if (hours <= 0)
            return 0;
        var now = time.GetUtcNow().UtcDateTime;
        var cutoff = now.AddHours(-hours);
        var due = await db.Set<OrderWarehouseShipment>().AsNoTracking()
            .Where(x => x.AftersaleId == null && x.FailedDeliveryRemindedAt == null &&
                        x.Parcels.Any(p => p.Status == ParcelStatus.DeliveryFailed) &&
                        !db.Set<FailedDeliveryAction>().Any(a => a.ShipmentId == x.Id) &&
                        db.Set<ShipmentTrackingEvent>().Where(e => e.OrderWarehouseShipmentId == x.Id && e.status == ShipmentStatus.DeliveryFailed)
                            .Max(e => (DateTime?)e.OccuredAt) <= cutoff)
            .OrderBy(x => x.Id)
            .Take(BatchSize)
            .Select(x => new { x.Id, x.OrderWarehouse.OrderId, x.OrderWarehouse.WarehouseId })
            .ToListAsync(ct);

        var reminded = 0;
        foreach (var s in due)
        {
            // ⚙️ Giành quyền nhắc có điều kiện trong cùng transaction với sự kiện outbox (hai instance → một lần)
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var claimed = await db.Set<OrderWarehouseShipment>()
                .Where(x => x.Id == s.Id && x.FailedDeliveryRemindedAt == null)
                .ExecuteUpdateAsync(x => x.SetProperty(e => e.FailedDeliveryRemindedAt, now), ct);
            if (claimed != 1)
                continue;
            outbox.Add(new FailedDeliveryUnhandled(s.OrderId, s.Id, s.WarehouseId, hours));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            reminded++;
        }
        return reminded;
    }
}

public sealed class FailedDeliveryReminderWorker(IServiceScopeFactory scopes, ILogger<FailedDeliveryReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var count = await scope.ServiceProvider.GetRequiredService<IFailedDeliveryReminderService>().CheckAsync(stoppingToken);
                if (count > 0)
                    logger.LogInformation("Giao thất bại chưa xử lý: nhắc {Count} shipment.", count);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Kiểm giao thất bại chưa xử lý thất bại.");
            }
        }
    }
}
