using ef;
using Microsoft.EntityFrameworkCore;

// s15v TD2–TD4 (design/refund-payouts.md): worker tự chuyển khoản hoàn cho khách.
// Chọn: khoản hoàn Approved + có tài khoản nhận (HT3) + chưa từng gửi. Công tắc / ngưỡng ở BusinessSettings (mặc định TẮT = quy trình tay).
// Trước khi gửi: hạn mức ngày + số dư (nếu nhà cung cấp có API số dư) — không đủ → giữ Approved, báo Admin (một lần / khoản / ngày), lượt sau thử lại.
// Gửi = IPaymentRefundService.SubmitPayoutAsync (giành quyền + lưu mã lệnh trước khi gọi, như hoàn VNPay); chưa rõ → đối soát, không gửi lại.
public static class RefundPayoutRules
{
    public const string InsufficientBalanceReason = "Tài khoản chi không đủ số dư";

    // TD3: quản lý cửa hàng duyệt hoàn chuyển khoản tới ngưỡng; vượt ngưỡng → chờ Admin duyệt
    public static bool ManagerMayApprove(decimal amount, int maxAmount) => amount <= maxAmount;

    public static bool WithinDailyLimit(decimal sentToday, decimal amount, int dailyLimit) => sentToday + amount <= dailyLimit;

    // Báo Admin về khoản bị chặn: tối đa một lần / ngày (UTC)
    public static bool ShouldAlert(DateTime? lastAlertAt, DateTime now) => lastAlertAt is not { } last || last.Date < now.Date;
}

// Admin cần xử lý: khoản hoàn chuyển tự động bị chặn (thiếu số dư / vượt hạn mức ngày)
public sealed record RefundPayoutBlocked(int RefundId, int OrderId, decimal Amount, string Currency, string Reason) : DomainEvent;

public interface IRefundPayoutService
{
    // Một lượt worker: số khoản đã gửi đi
    Task<int> ProcessAsync(CancellationToken ct = default);
}

public sealed class RefundPayoutService(
    StoreDbContext db,
    IPaymentRefundService refunds,
    PayoutProviderSelector payouts,
    IBusinessSettingsService settings,
    IDomainEventOutbox outbox,
    TimeProvider timeProvider,
    ILogger<RefundPayoutService> logger) : IRefundPayoutService
{
    private const int BatchSize = 50;

    public async Task<int> ProcessAsync(CancellationToken ct = default)
    {
        if (await settings.GetIntAsync(BusinessSettingKeys.RefundsAutoPayoutEnabled, ct) != 1 || payouts.Default is not { } provider)
            return 0;
        var dailyLimit = await settings.GetIntAsync(BusinessSettingKeys.RefundsAutoPayoutDailyLimit, ct);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var due = await db.Set<PaymentRefund>().AsNoTracking()
            .Where(x => x.Status == PaymentRefundStatus.Approved && x.RecipientAccountNumber != null && x.ProviderRequestId == null)
            .OrderBy(x => x.ApprovedAt).ThenBy(x => x.Id).Take(BatchSize).ToListAsync(ct);

        var sent = 0;
        foreach (var refund in due)
        {
            var today = now.Date;
            var sentToday = await db.Set<PaymentRefund>().Where(x => x.ProviderCode == provider.Code && x.SubmittedAt >= today
                    && x.Status != PaymentRefundStatus.Failed && x.Status != PaymentRefundStatus.Cancelled)
                .SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;
            if (!RefundPayoutRules.WithinDailyLimit(sentToday, refund.Amount, dailyLimit))
            {
                await BlockAsync(refund, $"Vượt hạn mức chuyển tự động trong ngày ({dailyLimit:N0})", now, ct);
                continue;
            }
            if (await provider.GetBalanceAsync(ct) is { } balance && balance < refund.Amount)
            {
                await BlockAsync(refund, $"{RefundPayoutRules.InsufficientBalanceReason} (còn {balance:N0}, cần {refund.Amount:N0})", now, ct);
                continue;
            }
            try
            {
                var result = await refunds.SubmitPayoutAsync(refund.Id, provider, ct);
                sent++;
                // Nhà cung cấp báo thiếu số dư lúc chuyển (không có API số dư): Failed, báo Admin nạp tiền rồi duyệt lại
                if (result.Status == PaymentRefundStatus.Failed && result.FailureReason?.Contains(RefundPayoutRules.InsufficientBalanceReason) == true)
                    outbox.Add(new RefundPayoutBlocked(refund.Id, refund.OrderId, refund.Amount, refund.Currency, RefundPayoutRules.InsufficientBalanceReason));
                await db.SaveChangesAsync(ct);
            }
            catch (Exception ex) when (ex is ConflictException or BadRequestException)
            {
                // Khoản vừa được xử lý ở nơi khác (Admin hoàn tay, quầy…): bỏ qua
                logger.LogWarning("Chuyển hoàn tự động khoản {RefundId}: bỏ qua ({Message}).", refund.Id, ex.Message);
                db.ChangeTracker.Clear();
            }
        }
        return sent;
    }

    // ⚙️ Báo một lần / khoản / ngày: đánh dấu có điều kiện rồi mới thêm sự kiện (worker chạy lặp / hai instance không báo trùng)
    private async Task BlockAsync(PaymentRefund refund, string reason, DateTime now, CancellationToken ct)
    {
        if (!RefundPayoutRules.ShouldAlert(refund.PayoutBlockedAt, now))
            return;
        var today = now.Date;
        if (await db.Set<PaymentRefund>().Where(x => x.Id == refund.Id && (x.PayoutBlockedAt == null || x.PayoutBlockedAt < today))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.PayoutBlockedAt, now).SetProperty(x => x.PayoutBlockedReason, reason), ct) == 0)
            return;
        outbox.Add(new RefundPayoutBlocked(refund.Id, refund.OrderId, refund.Amount, refund.Currency, reason));
        await db.SaveChangesAsync(ct);
    }
}

// Mỗi phút; tắt công tắc → không làm gì
public sealed class RefundPayoutWorker(IServiceScopeFactory scopes, ILogger<RefundPayoutWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var sent = await scope.ServiceProvider.GetRequiredService<IRefundPayoutService>().ProcessAsync(stoppingToken);
                if (sent > 0)
                    logger.LogInformation("Chuyển hoàn tự động: đã gửi {Count} khoản.", sent);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Chuyển hoàn tự động thất bại.");
            }
        }
    }
}
