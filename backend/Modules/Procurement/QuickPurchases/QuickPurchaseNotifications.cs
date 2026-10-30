using ef;
using Microsoft.EntityFrameworkCore;

// s15v F&B 1e-2: phiếu mua nhanh vượt hạn mức → báo Admin duyệt; Admin quyết định → báo người lập
public sealed class QuickPurchaseNotificationRule(INotificationPublisher publisher, INotificationRecipients recipients, StoreDbContext db)
    : IDomainEventHandler<QuickPurchaseReviewRequested>, IDomainEventHandler<QuickPurchaseReviewed>
{
    private const string Rule = nameof(QuickPurchaseNotificationRule);

    public async Task HandleAsync(QuickPurchaseReviewRequested e, CancellationToken cancellationToken)
    {
        var slip = await LoadAsync(e.QuickPurchaseId, cancellationToken);
        if (slip == null)
            return;
        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, Rule, "admin"), NotificationTypes.QuickPurchaseReviewPending, "Phiếu mua nhanh cần duyệt",
            $"{slip.Warehouse}: {QuickPurchaseRules.Code(slip.Id)} {AfterSaleNotification.Money(slip.TotalAmount, slip.Currency)} " +
            $"vượt hạn mức {AfterSaleNotification.Money(slip.ReviewThreshold, slip.Currency)} (đã nhập kho).",
            await recipients.AdminsAsync(cancellationToken), Data(slip.Id)), cancellationToken);
    }

    public async Task HandleAsync(QuickPurchaseReviewed e, CancellationToken cancellationToken)
    {
        var slip = await LoadAsync(e.QuickPurchaseId, cancellationToken);
        if (slip == null)
            return;
        var code = QuickPurchaseRules.Code(slip.Id);
        var (title, body) = slip.Status == QuickPurchaseStatus.Approved
            ? ($"Phiếu {code} đã được duyệt", $"Admin đã duyệt phiếu mua nhanh {code}.")
            : ($"Phiếu {code} không được duyệt", $"Admin không duyệt phiếu mua nhanh {code}: {slip.ReviewNote}");
        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, Rule, "creator"), NotificationTypes.QuickPurchaseReviewed, title, body, [slip.CreatedByUserId], Data(slip.Id)),
            cancellationToken);
    }

    private sealed record SlipInfo(int Id, string Warehouse, decimal TotalAmount, decimal ReviewThreshold, string Currency, QuickPurchaseStatus Status,
        string? ReviewNote, int CreatedByUserId);

    private Task<SlipInfo?> LoadAsync(int id, CancellationToken ct) =>
        (from x in db.Set<QuickPurchase>().AsNoTracking()
         join w in db.Set<Warehouse>() on x.WarehouseId equals w.Id
         where x.Id == id
         select new SlipInfo(x.Id, w.WarehouseName, x.TotalAmount, x.ReviewThreshold, x.Currency, x.Status, x.ReviewNote, x.CreatedByUserId))
        .SingleOrDefaultAsync(ct);

    private static object Data(int id) => new { entityType = "quickPurchase", entityId = id, link = $"/quick-purchases/{id}" };
}
