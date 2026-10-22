using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// s15q (loyalty-extras B, user duyệt 2026-10-22): điểm tiêu được tách khỏi điểm hạng (lô điểm + hạn dùng), Admin cộng / trừ
// tay có lý do bắt buộc, không cho âm, tùy chọn tính hạng; khách được báo; hoàn tiền sau khi đã tiêu điểm chỉ trừ tới 0.
public class LoyaltyAdjustmentTests
{
    private const int CustomerId = 3;

    private static ILoyaltyService Loyalty(IServiceProvider sp) => sp.GetRequiredService<ILoyaltyService>();

    [Fact]
    public void Wallet_rules_spend_soonest_expiring_points_first_and_ignore_expired_lots()
    {
        var now = new DateTime(2026, 10, 22, 0, 0, 0, DateTimeKind.Utc);
        LoyaltyWalletRules.Lot[] lots =
        [
            new(1, 100, null, null, now.AddDays(-30)),              // không hết hạn → dùng sau cùng
            new(2, 50, 20, now.AddDays(10), now.AddDays(-300)),    // còn 20, sắp hết hạn → dùng trước
            new(3, 70, null, now.AddDays(-1), now.AddDays(-400)),  // đã hết hạn → không tính
        ];
        Assert.Equal(120, LoyaltyWalletRules.Balance(lots, now));

        var takes = LoyaltyWalletRules.TakeExactly(lots, 50, now)!;
        Assert.Equal([(2, 20, 0), (1, 30, 70)], takes.Select(x => (x.EntryId, x.Points, x.RemainingAfter)));
        Assert.Null(LoyaltyWalletRules.TakeExactly(lots, 121, now));
        Assert.Equal(120, LoyaltyWalletRules.TakeUpTo(lots, 500, now).Sum(x => x.Points));
        Assert.Equal(now.AddMonths(12), LoyaltyWalletRules.ExpiresAt(now, 12));
        Assert.Null(LoyaltyWalletRules.ExpiresAt(now, 0));
    }

    [Fact]
    public async Task Admin_adjusts_points_with_a_reason_never_below_zero_and_the_customer_is_told()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<IOrderItemLifecycleService>().ConfirmOrderReceivedAsync(orderId));
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());

        app.ActAs(1, "Admin");
        var start = await app.RunAsync(sp => Loyalty(sp).GetStatusAsync(CustomerId));
        Assert.True(start.SpendablePoints > 0);
        await using (var db = app.CreateDbContext())
        {
            var earn = await db.Set<LoyaltyPointEntry>().AsNoTracking().SingleAsync(x => x.OrderId == orderId);
            Assert.Equal(earn.OccurredAt.AddMonths(12), earn.ExpiresAt);   // hạn mặc định 12 tháng, snapshot lúc cộng
        }

        Task<LoyaltyStatusDto> Adjust(int points, bool forRank = true, string? reason = "Kiểm thử") =>
            app.RunAsync(sp => Loyalty(sp).AdjustAsync(CustomerId, new LoyaltyAdjustmentRequest { Points = points, CountsForRank = forRank, Reason = reason }));

        await Assert.ThrowsAsync<BadRequestException>(() => Adjust(0));
        await Assert.ThrowsAsync<BadRequestException>(() => Adjust(10, reason: null));          // lý do bắt buộc
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Loyalty(sp).AdjustAsync(999999, new LoyaltyAdjustmentRequest { Points = 1, Reason = "x" })));

        // Tặng 50 điểm chỉ để tiêu (không tính hạng)
        var gift = await Adjust(50, forRank: false, reason: "Tri ân");
        Assert.Equal(start.SpendablePoints + 50, gift.SpendablePoints);
        Assert.Equal(start.Points, gift.Points);
        Assert.Contains(gift.RecentEntries, x => x is { Kind: LoyaltyEntryKind.Adjustment, Points: 50, CountsForRank: false, OrderId: null, Note: "Tri ân" });

        // Không trừ quá số điểm dùng được; trừ hợp lệ thì giảm cả điểm tiêu được và điểm hạng
        var tooMuch = await Assert.ThrowsAsync<BadRequestException>(() => Adjust(-(gift.SpendablePoints + 1)));
        Assert.Contains(gift.SpendablePoints.ToString(), tooMuch.Message);
        var taken = await Adjust(-20, reason: "Thu hồi điểm cộng nhầm");
        Assert.Equal(gift.SpendablePoints - 20, taken.SpendablePoints);
        Assert.Equal(start.Points - 20, taken.Points);

        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        await using (var db = app.CreateDbContext())
        {
            var notices = await db.UserNotifications.AsNoTracking().Include(x => x.Notification)
                .Where(x => x.UserId == CustomerId && x.Notification.NotificationType == NotificationTypes.LoyaltyPointsAdjusted)
                .Select(x => x.Notification.Message).ToListAsync();
            Assert.Equal(2, notices.Count);
            Assert.Contains(notices, x => x.Contains("+50") && x.Contains("Tri ân"));
        }

        // Khách không xem / điều chỉnh điểm người khác (điều chỉnh: [Authorize(Roles = "Admin")] — quét ở ControllerSweepTests)
        app.ActAs(2, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Loyalty(sp).GetStatusAsync(CustomerId)));
    }

    [Fact]
    public async Task Refund_after_points_were_spent_deducts_spendable_points_only_down_to_zero()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<IOrderItemLifecycleService>().ConfirmOrderReceivedAsync(orderId));
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());

        app.ActAs(1, "Admin");
        var spendable = (await app.RunAsync(sp => Loyalty(sp).GetStatusAsync(CustomerId))).SpendablePoints;
        await app.RunAsync(sp => Loyalty(sp).AdjustAsync(CustomerId, new LoyaltyAdjustmentRequest { Points = -(spendable - 5), CountsForRank = false, Reason = "đã dùng" }));

        // Hoàn gần hết tiền hàng → điểm hạng trừ đủ, điểm tiêu được chỉ còn 5 nên về 0 (không âm)
        int refundId;
        await using (var db = app.CreateDbContext())
        {
            var payment = await db.Set<es.Payment>().AsNoTracking().FirstAsync(x => x.OrderId == orderId);
            var paid = (await db.OrderItems.AsNoTracking().Where(x => x.OrderID == orderId).ToListAsync()).Sum(OrderItemPricing.PaidProductAmount);
            var refund = new PaymentRefund
            {
                PaymentId = payment.Id, OrderId = orderId, Amount = paid - 100_000m, ProductAmount = paid - 100_000m, Currency = "VND",
                Reason = PaymentRefundReason.AfterSaleReturn, Status = PaymentRefundStatus.Pending, IdempotencyKey = "wallet-refund-1", CreatedAt = DateTime.UtcNow
            };
            db.Set<PaymentRefund>().Add(refund);
            await db.SaveChangesAsync();
            refundId = refund.Id;
        }
        var refunds = (IServiceProvider sp) => sp.GetRequiredService<IPaymentRefundService>();
        await app.RunAsync(sp => refunds(sp).ApproveAsync(refundId, "ok"));
        await app.RunAsync(sp => refunds(sp).CompleteAsync(refundId, new CompletePaymentRefundDto { ProviderReference = "W-REF-1" }));
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());

        var after = await app.RunAsync(sp => Loyalty(sp).GetStatusAsync(CustomerId));
        Assert.Equal(0, after.SpendablePoints);
        Assert.Equal(10, after.Points);   // còn 100.000 / 10.000
    }
}
