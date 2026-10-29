using ef;
using es;
using Microsoft.EntityFrameworkCore;

// s15v E6e: hồ sơ hộ kinh doanh khai "doanh thu dưới 1 tỷ / năm" → hệ thống cộng doanh thu năm (đơn đã giao trong năm, theo phạm vi hồ sơ) và báo
// Admin + kế toán khi đạt `Invoice.RevenueAlertPercent` % rồi 100 % ngưỡng — để cập nhật diện (bắt buộc hóa đơn máy tính tiền), không tự đổi hồ sơ.
// Phạm vi: hồ sơ cửa hàng = đơn của cửa hàng đó; hồ sơ mặc định = đơn online + đơn của cửa hàng chưa có hồ sơ riêng.
// ⚠️ Doanh thu tính theo tổng tiền đơn đã giao (chưa trừ hàng trả) — đủ để cảnh báo sớm, kế toán đối chiếu sổ sách.
public sealed record InvoiceRevenueThresholdReached(int ProfileId, int? StoreId, int Level, decimal Revenue, int Year) : DomainEvent;

public interface IInvoiceRevenueThresholdService
{
    Task<int> CheckAsync(CancellationToken ct = default);
}

public sealed class InvoiceRevenueThresholdService(
    StoreDbContext db, IBusinessSettingsService settings, IDomainEventOutbox outbox, TimeProvider timeProvider) : IInvoiceRevenueThresholdService
{
    public async Task<int> CheckAsync(CancellationToken ct = default)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var yearStart = new DateTime(now.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var percent = await settings.GetIntAsync(BusinessSettingKeys.InvoiceRevenueAlertPercent, ct);
        var profiles = await db.Set<InvoiceIssuerProfile>().AsNoTracking().ToListAsync(ct);
        var storesWithOwn = profiles.Where(x => x.StoreId != null).Select(x => x.StoreId!.Value).ToList();
        var delivered = db.Set<Order>().AsNoTracking().Where(x => x.DeliveredAt >= yearStart &&
            (x.OrderFulfillmentStatus == OrderFulfillmentStatus.Delivered || x.OrderFulfillmentStatus == OrderFulfillmentStatus.CustomerReceived ||
             x.OrderFulfillmentStatus == OrderFulfillmentStatus.Completed));

        var alerted = 0;
        foreach (var profile in profiles.Where(InvoiceRevenueThresholdRules.Applies))
        {
            var scope = profile.StoreId is { } storeId
                ? delivered.Where(x => x.StoreId == storeId)
                : delivered.Where(x => x.StoreId == null || !storesWithOwn.Contains(x.StoreId.Value));
            var revenue = await scope.SumAsync(x => (decimal?)x.TotalAmount, ct) ?? 0m;
            var level = InvoiceRevenueThresholdRules.Level(revenue, percent);
            if (!InvoiceRevenueThresholdRules.ShouldAlert(profile.RevenueAlertYear, profile.RevenueAlertLevel, now.Year, level))
                continue;
            // ⚙️ Báo một lần / mức / năm: ghi mức có điều kiện rồi mới phát sự kiện (worker chạy lặp / hai instance không báo trùng)
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            if (await db.Set<InvoiceIssuerProfile>()
                    .Where(x => x.Id == profile.Id && (x.RevenueAlertYear != now.Year || x.RevenueAlertLevel < level))
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevenueAlertYear, now.Year).SetProperty(x => x.RevenueAlertLevel, level), ct) == 0)
                continue;
            outbox.Add(new InvoiceRevenueThresholdReached(profile.Id, profile.StoreId, level, revenue, now.Year));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            alerted++;
        }
        return alerted;
    }
}

// Mỗi 6 giờ (doanh thu đổi chậm)
public sealed class InvoiceRevenueThresholdWorker(IServiceScopeFactory scopes, ILogger<InvoiceRevenueThresholdWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(6));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var alerted = await scope.ServiceProvider.GetRequiredService<IInvoiceRevenueThresholdService>().CheckAsync(stoppingToken);
                if (alerted > 0)
                    logger.LogInformation("Ngưỡng doanh thu hóa đơn: {Count} hồ sơ cần cập nhật diện.", alerted);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Kiểm ngưỡng doanh thu hóa đơn thất bại.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

public sealed class InvoiceRevenueThresholdNotificationRule(INotificationPublisher publisher, INotificationRecipients recipients)
    : IDomainEventHandler<InvoiceRevenueThresholdReached>
{
    private const string Rule = nameof(InvoiceRevenueThresholdNotificationRule);

    public async Task HandleAsync(InvoiceRevenueThresholdReached e, CancellationToken cancellationToken)
    {
        var people = (await recipients.AdminsAsync(cancellationToken)).Concat(await recipients.AccountantsAsync(cancellationToken)).Distinct().ToList();
        if (people.Count == 0)
            return;
        var scope = e.StoreId == null ? "hồ sơ mặc định" : $"hồ sơ cửa hàng #{e.StoreId}";
        var message = e.Level >= 2
            ? $"Doanh thu năm {e.Year} ({scope}) đã đạt {e.Revenue:N0} ≥ 1 tỷ: cập nhật diện hộ kinh doanh (hóa đơn khởi tạo từ máy tính tiền) và đăng ký với cơ quan thuế."
            : $"Doanh thu năm {e.Year} ({scope}) đã đạt {e.Revenue:N0}, gần ngưỡng 1 tỷ: chuẩn bị đăng ký hóa đơn khởi tạo từ máy tính tiền.";
        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, Rule, "accounting"), NotificationTypes.InvoiceRevenueThreshold, "Doanh thu gần / vượt ngưỡng hóa đơn", message,
            people, new { entityType = "invoiceIssuer", entityId = e.ProfileId, link = "/admin/invoice-issuers" }), cancellationToken);
    }
}
