using ef;
using es;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

// F&B 3a-2 (design/food-step3.md LT9, LT5): cảnh báo lô sắp hết hạn trong N ngày / đã hết hạn còn tồn → báo người phụ trách kho
// (cùng công tắc + tùy chọn tắt của cảnh báo tồn thấp); quản lý đổi hạn một lô (ngoại lệ dùng hàng hết hạn / sửa nhập sai) có lý do + ghi lại.
// ⚙️ Mỗi lô báo đúng một lần mỗi loại (cờ thời điểm trên lô); đổi hạn → xóa cờ để báo lại theo hạn mới.
public sealed record StockLotsExpiring(int WarehouseId, IReadOnlyList<int> SoonLotIds, IReadOnlyList<int> ExpiredLotIds, int AlertDays) : DomainEvent;
public sealed record StockLotExpiryChangeDto(int ChangeId, DateTime? PreviousExpiresAt, DateTime ExpiresAt, DateTime ChangedAt, int ChangedByUserId, string Reason);

public class ChangeStockLotExpiryDto
{
    public DateTime ExpiresAt { get; set; }
    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(500)] public string Reason { get; set; } = "";
}

public static class StockLotAlertRules
{
    // Sắp hết hạn: còn hạn nhưng hết trong N ngày; đã hết hạn: tới hạn. Chỉ lô còn hàng, có hạn, chưa báo loại đó
    public static bool NewlyExpired(StockLot lot, DateTime now) =>
        lot is { Remaining: > 0, ExpiresAt: { } e, ExpiredAlertedAt: null } && e <= now;

    // Lọc đúng loại CHƯA báo trước Take: lô đã báo không chiếm cả batch khiến lô phía sau bị đói.
    public static Expression<Func<StockLot, bool>> Due(DateTime now, DateTime until) => lot => lot.Remaining > 0 && lot.ExpiresAt != null &&
        ((lot.ExpiresAt <= now && lot.ExpiredAlertedAt == null) || (lot.ExpiresAt > now && lot.ExpiresAt <= until && lot.ExpiryAlertedAt == null));
}

public interface IStockLotAlertService
{
    // Worker / Admin: đánh dấu + phát sự kiện theo kho → số lô vừa báo
    Task<int> CheckAsync(CancellationToken ct = default);
    // LT5: quản lý / người thao tác kho đổi hạn một lô (lý do bắt buộc, giữ hạn gốc)
    Task<StockLotDto> ChangeExpiryAsync(int lotId, ChangeStockLotExpiryDto dto, CancellationToken ct = default);
    Task<List<StockLotExpiryChangeDto>> HistoryAsync(int lotId, CancellationToken ct = default);
}

public sealed class StockLotAlertService(StoreDbContext db, IBusinessSettingsService settings, IDomainEventOutbox outbox, IStockOperators operators,
    ICurrentUserService currentUser, TimeProvider time) : IStockLotAlertService
{
    public async Task<int> CheckAsync(CancellationToken ct = default)
    {
        if (await settings.GetIntAsync(BusinessSettingKeys.InventoryLotTrackingEnabled, ct) != 1
            || await settings.GetIntAsync(BusinessSettingKeys.InventoryLowStockAlertsEnabled, ct) != 1)
            return 0;
        var now = time.GetUtcNow().UtcDateTime;
        var days = await settings.GetIntAsync(BusinessSettingKeys.InventoryExpiryAlertDays, ct);
        var until = now.AddDays(days);
        var trackedProducts = db.Set<StockLotProduct>().Where(x => x.TracksExpiry).Select(x => x.ProductId);
        var trackedVariants = db.Set<ProductVariants>().Where(x => trackedProducts.Contains(x.ProductID)).Select(x => x.Id);
        var candidates = await db.Set<StockLot>().AsNoTracking().Where(StockLotAlertRules.Due(now, until))
            .Where(x => trackedVariants.Contains(x.ProductVariantId))
            .OrderBy(x => x.Id).Take(1000).ToListAsync(ct);
        var count = 0;
        foreach (var group in candidates.GroupBy(x => x.WarehouseId))
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var soon = new List<int>();
            var expired = new List<int>();
            foreach (var lot in group)
            {
                var claim = db.Set<StockLot>().Where(StockLotAlertRules.Due(now, until))
                    .Where(x => x.Id == lot.Id && x.ExpiresAt == lot.ExpiresAt && x.ExpiryChangedAt == lot.ExpiryChangedAt);
                var isExpired = StockLotAlertRules.NewlyExpired(lot, now);
                var won = isExpired
                    ? await claim.ExecuteUpdateAsync(s => s.SetProperty(x => x.ExpiredAlertedAt, now), ct)
                    : await claim.ExecuteUpdateAsync(s => s.SetProperty(x => x.ExpiryAlertedAt, now), ct);
                if (won == 1) (isExpired ? expired : soon).Add(lot.Id);
            }
            if (soon.Count == 0 && expired.Count == 0)
                continue;
            outbox.Add(new StockLotsExpiring(group.Key, soon, expired, days) { OccurredAt = now });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            count += soon.Count + expired.Count;
        }
        return count;
    }

    public async Task<StockLotDto> ChangeExpiryAsync(int lotId, ChangeStockLotExpiryDto dto, CancellationToken ct = default)
    {
        var lot = await db.Set<StockLot>().SingleOrDefaultAsync(x => x.Id == lotId, ct) ?? throw new NotFoundException("Không tìm thấy lô.");
        // Admin mọi kho; còn lại người thao tác kho (quản lý cửa hàng / nhân viên kho) của kho đó — như các phiếu kho khác
        if (!currentUser.IsInRole("Admin"))
            await operators.EnsureCanOperateAsync(lot.WarehouseId, ct);
        var reason = OrderNoteRules.NormalizeOrderNote(dto.Reason) ?? throw new BadRequestException("Cần lý do đổi hạn lô.");
        if (dto.ExpiresAt == default) throw new BadRequestException("Cần nhập hạn sử dụng mới.");
        var expiresAt = dto.ExpiresAt.Kind == DateTimeKind.Local ? dto.ExpiresAt.ToUniversalTime() : DateTime.SpecifyKind(dto.ExpiresAt, DateTimeKind.Utc);
        var now = time.GetUtcNow().UtcDateTime;
        if (lot.ExpiresAt != expiresAt)
        {
            db.Add(new StockLotExpiryChange { StockLotId = lot.Id, PreviousExpiresAt = lot.ExpiresAt, ExpiresAt = expiresAt,
                ChangedAt = now, ChangedByUserId = currentUser.UserId, Reason = reason });
            if (lot.ExpiryChangedAt == null) lot.OriginalExpiresAt = lot.ExpiresAt;
            (lot.ExpiresAt, lot.ExpiryChangedAt, lot.ExpiryChangedByUserId, lot.ExpiryChangeReason) = (expiresAt, now, currentUser.UserId, reason);
            (lot.ExpiryAlertedAt, lot.ExpiredAlertedAt) = (null, null);
            // Worker có thể vừa ghi cờ sau lúc ta đọc lot; ép UPDATE null kể cả snapshot lúc đọc cũng null.
            db.Entry(lot).Property(x => x.ExpiryAlertedAt).IsModified = true;
            db.Entry(lot).Property(x => x.ExpiredAlertedAt).IsModified = true;
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { throw new ConflictException("Hạn lô vừa thay đổi, vui lòng tải lại."); }
        }
        var sku = await db.Set<ProductVariants>().Where(x => x.Id == lot.ProductVariantId).Select(x => x.SKU).SingleAsync(ct);
        return StockLotRules.ToDto(lot, sku, now);
    }

    public async Task<List<StockLotExpiryChangeDto>> HistoryAsync(int lotId, CancellationToken ct = default)
    {
        var warehouseId = await db.Set<StockLot>().Where(x => x.Id == lotId).Select(x => (int?)x.WarehouseId).SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("Không tìm thấy lô.");
        if (!currentUser.IsInRole("Admin")) await operators.EnsureCanOperateAsync(warehouseId, ct);
        return await db.Set<StockLotExpiryChange>().AsNoTracking().Where(x => x.StockLotId == lotId).OrderByDescending(x => x.Id).Take(200)
            .Select(x => new StockLotExpiryChangeDto(x.Id, x.PreviousExpiresAt, x.ExpiresAt, x.ChangedAt, x.ChangedByUserId, x.Reason)).ToListAsync(ct);
    }
}

public sealed class StockLotAlertWorker(IServiceScopeFactory scopes, ILogger<StockLotAlertWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var count = await scope.ServiceProvider.GetRequiredService<IStockLotAlertService>().CheckAsync(stoppingToken);
                if (count > 0)
                    logger.LogInformation("Lô sắp / đã hết hạn: báo {Count} lô.", count);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Kiểm hạn sử dụng lô thất bại.");
            }
        }
    }
}

// Người phụ trách kho (quản lý cửa hàng, nhân viên kho) trừ người đã tắt cảnh báo tồn thấp
public sealed class StockLotExpiryNotificationRule(INotificationPublisher publisher, IStockOperators operators, StoreDbContext db)
    : IDomainEventHandler<StockLotsExpiring>
{
    public async Task HandleAsync(StockLotsExpiring e, CancellationToken cancellationToken)
    {
        var users = await operators.UserIdsAsync([e.WarehouseId], cancellationToken);
        var muted = await db.Set<LowStockAlertPreference>().Where(x => users.Contains(x.UserId) && !x.Enabled).Select(x => x.UserId).ToListAsync(cancellationToken);
        var recipients = users.Except(muted).ToList();
        if (recipients.Count == 0)
            return;
        var ids = e.SoonLotIds.Concat(e.ExpiredLotIds).ToList();
        // Sự kiện chờ gửi mà lô đã dùng hết / đã đổi hạn: bỏ phần cảnh báo cũ.
        var lots = await db.Set<StockLot>().AsNoTracking().Where(x => ids.Contains(x.Id) && x.Remaining > 0 &&
                ((e.SoonLotIds.Contains(x.Id) && x.ExpiryAlertedAt == e.OccurredAt) ||
                 (e.ExpiredLotIds.Contains(x.Id) && x.ExpiredAlertedAt == e.OccurredAt)))
            .Join(db.Set<ProductVariants>(), l => l.ProductVariantId, v => v.Id, (l, v) => new { l.Id, l.Remaining, l.ExpiresAt, v.SKU, v.Product.ProductName })
            .ToListAsync(cancellationToken);
        string Line(int id) => lots.FirstOrDefault(x => x.Id == id) is { } l ? $"{l.ProductName} ({l.SKU}) còn {l.Remaining}, hạn {l.ExpiresAt:dd/MM HH:mm}" : $"lô #{id}";
        var present = lots.Select(x => x.Id).ToHashSet();
        var expiredIds = e.ExpiredLotIds.Where(present.Contains).ToList();
        var soonIds = e.SoonLotIds.Where(present.Contains).ToList();
        var parts = new List<string>();
        if (expiredIds.Count > 0)
            parts.Add("Đã hết hạn: " + string.Join("; ", expiredIds.Select(Line)));
        if (soonIds.Count > 0)
            parts.Add("Sắp hết hạn: " + string.Join("; ", soonIds.Select(Line)));
        if (parts.Count == 0) return;
        var warehouse = await db.Set<Warehouse>().AsNoTracking().Where(x => x.Id == e.WarehouseId).Select(x => x.WarehouseName).FirstOrDefaultAsync(cancellationToken);
        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, nameof(StockLotExpiryNotificationRule), "operators"), NotificationTypes.StockLotsExpiryAlert, "Hàng sắp / đã hết hạn",
            $"{warehouse ?? "Kho #" + e.WarehouseId}: {string.Join(". ", parts)}.", recipients,
            new { entityType = "warehouse", entityId = e.WarehouseId, link = $"/inventory/lots?warehouseId={e.WarehouseId}&expiringWithinDays={e.AlertDays}" }), cancellationToken);
    }
}
