using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Tích điểm hạng thành viên (user duyệt 2026-10-21): điểm khi đơn Completed theo tiền hàng đã trả (không phí ship),
// hoàn tiền sau đó trừ điểm, tỷ lệ trong BusinessSettings, hạng = hạng cao nhất đủ điểm trong cửa sổ ExpirationDays,
// lên hạng ngay, xuống hạng khi hết kỳ; sự kiện xử lý lại không cộng/trừ 2 lần.
public class LoyaltyWorkflowTests
{
    private const int CustomerId = 3;

    private static ILoyaltyService Loyalty(IServiceProvider sp) => sp.GetRequiredService<ILoyaltyService>();
    private static Task<int> DispatchAsync(AppHarness app) =>
        app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());

    [Fact]
    public void Rules_points_rank_resolution_and_transitions()
    {
        Assert.Equal(6, LoyaltyRules.PointsFor(69_999m, 10_000));
        Assert.Equal(0, LoyaltyRules.PointsFor(-5m, 10_000));

        var now = new DateTime(2026, 10, 21, 0, 0, 0, DateTimeKind.Utc);
        var silver = new LoyaltyRules.RankInfo(1, 0, 365);
        var gold = new LoyaltyRules.RankInfo(2, 100, 365);
        var diamond = new LoyaltyRules.RankInfo(3, 500, null);
        var entries = new List<LoyaltyRules.Entry> { new(80, now.AddDays(-10)), new(50, now.AddDays(-400)), new(-5, now.AddDays(-1)) };

        // Cửa sổ 365 ngày: 80 − 5 = 75 < 100 → Bạc; Kim cương không giới hạn: 125 < 500
        var resolved = LoyaltyRules.Resolve([silver, gold, diamond], entries, now);
        Assert.Equal((1, 75), (resolved.Rank!.RankId, resolved.Points));
        entries.Add(new(30, now));
        Assert.Equal(2, LoyaltyRules.Resolve([silver, gold, diamond], entries, now).Rank!.RankId);
        Assert.Null(LoyaltyRules.Resolve([gold], [new(10, now)], now).Rank);

        Assert.Equal(LoyaltyRules.Change.Assign, LoyaltyRules.Decide(null, false, null, silver, now));
        Assert.Equal(LoyaltyRules.Change.Upgrade, LoyaltyRules.Decide(silver, true, now.AddDays(100), gold, now));
        Assert.Equal(LoyaltyRules.Change.Keep, LoyaltyRules.Decide(gold, true, now.AddDays(1), silver, now));       // chưa hết kỳ: giữ hạng
        Assert.Equal(LoyaltyRules.Change.Downgrade, LoyaltyRules.Decide(gold, true, now, silver, now));            // hết kỳ: xuống
        Assert.Equal(LoyaltyRules.Change.Renew, LoyaltyRules.Decide(gold, true, now.AddDays(-1), gold, now));
        Assert.Equal(LoyaltyRules.Change.Downgrade, LoyaltyRules.Decide(gold, false, now.AddDays(30), silver, now)); // hạng bị tắt
        Assert.Equal(LoyaltyRules.Change.Drop, LoyaltyRules.Decide(gold, true, now.AddDays(-1), null, now));
        Assert.Null(LoyaltyRules.ValidUntil(diamond, now));
    }

    private static async Task<(AppHarness App, int OrderId, decimal PaidProducts, int Silver, int Gold, int Diamond)> CompletedOrderAsync()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();

        app.ActAs(1, "Admin");
        var ranks = (IServiceProvider sp) => sp.GetRequiredService<IRankService>();
        var silver = await app.RunAsync(sp => ranks(sp).CreateRank(new CreateRankDto { RankName = "LT Bạc", RequiredPoints = 0, ExpirationDays = 365 }));
        var gold = await app.RunAsync(sp => ranks(sp).CreateRank(new CreateRankDto { RankName = "LT Vàng", RequiredPoints = 1_000, ExpirationDays = 365 }));
        var diamond = await app.RunAsync(sp => ranks(sp).CreateRank(new CreateRankDto { RankName = "LT Kim cương", RequiredPoints = 1_000_000, ExpirationDays = 365 }));
        // Rank seed (nếu có) không được lẫn vào phép xếp hạng của test
        await using (var db = app.CreateDbContext())
        {
            foreach (var rank in await db.Set<es.Rank>().Where(x => !x.RankName.StartsWith("LT ")).ToListAsync())
                rank.IsActive = false;
            await db.SaveChangesAsync();
        }

        decimal paid;
        await using (var db = app.CreateDbContext())
            paid = (await db.OrderItems.AsNoTracking().Where(x => x.OrderID == orderId).ToListAsync()).Sum(OrderItemPricing.PaidProductAmount);

        app.ActAs(CustomerId, "Customer");
        var status = await app.RunAsync(sp => sp.GetRequiredService<IOrderItemLifecycleService>().ConfirmOrderReceivedAsync(orderId));
        Assert.Equal(OrderFulfillmentStatus.Completed, status);
        await DispatchAsync(app);
        return (app, orderId, paid, silver.RankId, gold.RankId, diamond.RankId);
    }

    private static async Task<es.UserRank?> CurrentRankAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<es.UserRank>().AsNoTracking().SingleOrDefaultAsync(x => x.UserId == CustomerId && x.ExpiredAt == null);
    }

    [Fact]
    public async Task Completed_order_earns_points_once_and_upgrades_immediately()
    {
        var (app, orderId, paid, _, gold, _) = await CompletedOrderAsync();
        await using var _d = app;
        var expected = (int)Math.Floor(paid / 10_000m);   // mặc định 10.000 / điểm, không gồm phí ship
        Assert.True(expected >= 1_000);

        await using (var db = app.CreateDbContext())
        {
            var earn = await db.Set<LoyaltyPointEntry>().AsNoTracking().SingleAsync(x => x.OrderId == orderId);
            Assert.Equal((LoyaltyEntryKind.Earn, expected, paid, 10_000), (earn.Kind, earn.Points, earn.BasisAmount, earn.MoneyPerPoint));
        }
        var current = await CurrentRankAsync(app);
        Assert.Equal((gold, expected), (current!.RankId, current.CurrentPoints));
        Assert.NotNull(current.RecentUpRankAt);
        Assert.NotNull(current.ValidUntil);

        // Xử lý lại (sự kiện lặp / worker bù) không cộng lần 2, không tạo hạng thứ 2
        await app.RunAsync(sp => Loyalty(sp).AwardForOrderAsync(orderId));
        await app.RunAsync(sp => Loyalty(sp).ProcessDueAsync());
        await using (var db = app.CreateDbContext())
        {
            Assert.Equal(1, await db.Set<LoyaltyPointEntry>().CountAsync(x => x.OrderId == orderId));
            Assert.Equal(1, await db.Set<es.UserRank>().CountAsync(x => x.UserId == CustomerId && x.ExpiredAt == null));
        }

        // Khách xem điểm của mình; người khác không xem được
        var status = await app.RunAsync(sp => Loyalty(sp).GetStatusAsync(CustomerId));
        Assert.Equal(("LT Vàng", expected, "LT Kim cương"), (status.RankName, status.Points, status.NextRankName));
        Assert.Equal(1_000_000 - expected, status.PointsToNextRank);
        app.ActAs(2, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Loyalty(sp).GetStatusAsync(CustomerId)));
    }

    [Fact]
    public async Task Refund_after_completion_deducts_at_the_snapshot_rate_and_rank_drops_only_when_the_period_ends()
    {
        var (app, orderId, paid, silver, gold, _) = await CompletedOrderAsync();
        await using var _d = app;

        // Admin đổi tỷ lệ sau khi cộng: trừ điểm vẫn theo tỷ lệ lúc cộng
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>().UpdateAsync(BusinessSettingKeys.LoyaltyMoneyPerPoint, 1, "test"));

        // Hoàn gần hết tiền hàng (qua sổ hoàn tiền: tạo → duyệt → hoàn tất phát RefundStatusChanged)
        var refundAmount = paid - 5_000_000m;
        int refundId;
        await using (var db = app.CreateDbContext())
        {
            var payment = await db.Set<es.Payment>().AsNoTracking().FirstAsync(x => x.OrderId == orderId);
            var refund = new PaymentRefund
            {
                PaymentId = payment.Id, OrderId = orderId, Amount = refundAmount, ProductAmount = refundAmount, Currency = "VND",
                Reason = PaymentRefundReason.AfterSaleReturn, Status = PaymentRefundStatus.Pending, IdempotencyKey = "loyalty-test-1", CreatedAt = DateTime.UtcNow
            };
            db.Set<PaymentRefund>().Add(refund);
            await db.SaveChangesAsync();
            refundId = refund.Id;
        }
        var refunds = (IServiceProvider sp) => sp.GetRequiredService<IPaymentRefundService>();
        await app.RunAsync(sp => refunds(sp).ApproveAsync(refundId, "ok"));
        await app.RunAsync(sp => refunds(sp).CompleteAsync(refundId, new CompletePaymentRefundDto { ProviderReference = "LT-REF-1" }));
        await DispatchAsync(app);

        var earned = (int)Math.Floor(paid / 10_000m);
        await using (var db = app.CreateDbContext())
        {
            var deduct = await db.Set<LoyaltyPointEntry>().AsNoTracking().SingleAsync(x => x.PaymentRefundId == refundId);
            Assert.Equal((LoyaltyEntryKind.RefundDeduct, 500 - earned), (deduct.Kind, deduct.Points));   // còn 5.000.000 / 10.000 = 500
        }
        await app.RunAsync(sp => Loyalty(sp).ApplyRefundAsync(refundId));   // lặp lại: không trừ lần 2
        await using (var db = app.CreateDbContext())
            Assert.Equal(500, await db.Set<LoyaltyPointEntry>().Where(x => x.UserId == CustomerId).SumAsync(x => x.Points));

        // Còn 500 điểm < 1.000 nhưng chưa hết kỳ → vẫn Vàng (điểm hiển thị cập nhật)
        var current = await CurrentRankAsync(app);
        Assert.Equal((gold, 500), (current!.RankId, current.CurrentPoints));

        // Hết kỳ → worker xuống Bạc, giữ lịch sử
        await using (var db = app.CreateDbContext())
        {
            var row = await db.Set<es.UserRank>().SingleAsync(x => x.Id == current.Id);
            row.ValidUntil = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }
        await app.RunAsync(sp => Loyalty(sp).ProcessDueAsync());
        var after = await CurrentRankAsync(app);
        Assert.Equal(silver, after!.RankId);
        Assert.NotNull(after.RecentDownRankAt);
        await using (var db = app.CreateDbContext())
            Assert.NotNull((await db.Set<es.UserRank>().AsNoTracking().SingleAsync(x => x.Id == current.Id)).ExpiredAt);
    }

    [Fact]
    public async Task Customers_without_a_rank_get_the_zero_point_rank_from_the_worker()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        await using (var db = app.CreateDbContext())
        {
            foreach (var rank in await db.Set<es.Rank>().ToListAsync())
                rank.IsActive = false;
            await db.SaveChangesAsync();
        }
        Assert.Equal(0, await app.RunAsync(sp => Loyalty(sp).ProcessDueAsync()));   // không có hạng 0 điểm → không làm gì

        var basic = await app.RunAsync(sp => sp.GetRequiredService<IRankService>().CreateRank(new CreateRankDto { RankName = "LT Thành viên", RequiredPoints = 0 }));
        Assert.True(await app.RunAsync(sp => Loyalty(sp).ProcessDueAsync()) > 0);
        var current = await CurrentRankAsync(app);
        Assert.Equal(basic.RankId, current!.RankId);
        Assert.Null(current.ValidUntil);   // hạng không hết hạn
        await using (var db = app.CreateDbContext())
            Assert.False(await db.Set<es.UserRank>().AnyAsync(x => x.UserId == 1 && x.ExpiredAt == null));   // Admin không nhận hạng
    }

    // s15q (loyalty-extras C): báo khách khi lên hạng / xuống hạng; nhắc 1 lần trước khi hết kỳ nếu sẽ xuống hạng
    [Fact]
    public void Rules_outlook_at_period_end()
    {
        var end = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var silver = new LoyaltyRules.RankInfo(1, 0, 365);
        var gold = new LoyaltyRules.RankInfo(2, 100, 365);
        // 150 điểm nhưng 120 điểm rơi khỏi cửa sổ trước ngày hết kỳ → còn 30 → xuống Bạc, thiếu 70
        List<LoyaltyRules.Entry> entries = [new(120, end.AddDays(-370)), new(30, end.AddDays(-10))];
        var outlook = LoyaltyRules.OutlookAtPeriodEnd(gold, [silver, gold], entries, end);
        Assert.Equal((1, 70), (outlook!.NewRank!.RankId, outlook.PointsMissing));
        Assert.Null(LoyaltyRules.OutlookAtPeriodEnd(gold, [silver, gold], [new(100, end.AddDays(-5))], end));   // giữ được
        Assert.Null(LoyaltyRules.OutlookAtPeriodEnd(gold, [gold], entries, end)!.NewRank);                       // mất hạng
    }

    [Fact]
    public async Task Customer_is_told_about_upgrade_reminded_once_before_expiry_and_told_about_downgrade()
    {
        var (app, _, _, _, gold, _) = await CompletedOrderAsync();
        await using var _d = app;

        async Task<List<(NotificationTypes Type, string Message)>> InboxAsync()
        {
            await DispatchAsync(app);
            await using var db = app.CreateDbContext();
            return (await db.UserNotifications.AsNoTracking().Include(x => x.Notification).Where(x => x.UserId == CustomerId).ToListAsync())
                .Where(x => x.Notification.NotificationType is NotificationTypes.MembershipRankUpgraded or NotificationTypes.MembershipRankDowngraded or NotificationTypes.MembershipRankExpiring)
                .Select(x => (x.Notification.NotificationType, x.Notification.Message)).ToList();
        }

        var upgraded = Assert.Single(await InboxAsync());
        Assert.Equal(NotificationTypes.MembershipRankUpgraded, upgraded.Type);
        Assert.Contains("LT Vàng", upgraded.Message);

        // Còn 3 ngày hết kỳ, điểm tích đã cũ (sẽ rơi khỏi cửa sổ 365 ngày) → nhắc 1 lần
        var current = (await CurrentRankAsync(app))!;
        await using (var db = app.CreateDbContext())
        {
            (await db.Set<es.UserRank>().SingleAsync(x => x.Id == current.Id)).ValidUntil = DateTime.UtcNow.AddDays(3);
            foreach (var entry in await db.Set<LoyaltyPointEntry>().Where(x => x.UserId == CustomerId).ToListAsync())
                entry.OccurredAt = DateTime.UtcNow.AddDays(-364);
            await db.SaveChangesAsync();
        }
        await app.RunAsync(sp => Loyalty(sp).ProcessDueAsync());
        await app.RunAsync(sp => Loyalty(sp).ProcessDueAsync());
        var expiring = (await InboxAsync()).Where(x => x.Type == NotificationTypes.MembershipRankExpiring).ToList();
        Assert.Contains("LT Bạc", Assert.Single(expiring).Message);

        // Hết kỳ (điểm đã ra khỏi cửa sổ 365 ngày) → xuống Bạc + báo
        await using (var db = app.CreateDbContext())
        {
            (await db.Set<es.UserRank>().SingleAsync(x => x.Id == current.Id)).ValidUntil = DateTime.UtcNow.AddMinutes(-1);
            foreach (var entry in await db.Set<LoyaltyPointEntry>().Where(x => x.UserId == CustomerId).ToListAsync())
                entry.OccurredAt = DateTime.UtcNow.AddDays(-400);
            await db.SaveChangesAsync();
        }
        await app.RunAsync(sp => Loyalty(sp).ProcessDueAsync());
        var downgraded = Assert.Single(await InboxAsync(), x => x.Type == NotificationTypes.MembershipRankDowngraded);
        Assert.Contains("LT Bạc", downgraded.Message);
        Assert.NotEqual(gold, (await CurrentRankAsync(app))!.RankId);
    }
}
