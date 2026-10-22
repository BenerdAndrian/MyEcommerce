using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// s15q (loyalty-extras A, user duyệt 2026-10-22/23): dùng điểm giảm giá khi checkout. Mọi điều kiện là cài đặt Admin
// (bật/tắt, 1 điểm = 100đ, tối đa 50 % tiền hàng sau khuyến mại + voucher, tối thiểu 10 điểm, hạn điểm 12 tháng);
// thứ tự cố định: sau khuyến mại và voucher. Trừ điểm khi đặt (cùng transaction), hủy đơn trả lại, tiền thực trả
// từng dòng đã trừ phần điểm (hoàn tiền / tích điểm / hóa đơn theo tiền mặt), điểm không tính hạng.
public class LoyaltyRedeemTests
{
    private const int CustomerId = 3;

    private static ILoyaltyService Loyalty(IServiceProvider sp) => sp.GetRequiredService<ILoyaltyService>();
    private static ICheckoutService Checkout(IServiceProvider sp) => sp.GetRequiredService<ICheckoutService>();

    [Fact]
    public void Redeem_rules_cap_minimum_balance_and_clamp()
    {
        var terms = new LoyaltyRedeemRules.Terms(100, 50, 10);
        Assert.Equal(500, LoyaltyRedeemRules.MaxPointsForOrder(100_000m, terms));   // 50 % × 100.000 / 100
        Assert.Equal(0, LoyaltyRedeemRules.MaxPointsForOrder(0m, terms));
        Assert.Equal(25_000m, LoyaltyRedeemRules.Discount(250, terms));

        Assert.Null(LoyaltyRedeemRules.Validate(0, 0, 0m, terms));
        Assert.Contains("tối thiểu 10", LoyaltyRedeemRules.Validate(9, 1000, 100_000m, terms));
        Assert.Contains("còn 300", LoyaltyRedeemRules.Validate(400, 300, 100_000m, terms));
        Assert.Contains("tối đa 500", LoyaltyRedeemRules.Validate(501, 1000, 100_000m, terms));
        Assert.Null(LoyaltyRedeemRules.Validate(500, 1000, 100_000m, terms));

        Assert.Equal(400, LoyaltyRedeemRules.Clamp(400, 100_000m, terms));
        Assert.Equal(100, LoyaltyRedeemRules.Clamp(400, 20_000m, terms));     // tiền hàng giảm → hạ về tối đa
        Assert.Equal(0, LoyaltyRedeemRules.Clamp(400, 1_000m, terms));        // tối đa 5 < tối thiểu 10 → bỏ dùng điểm
    }

    private sealed record Ready(AppHarness App, Guid SessionId, CheckoutResultDto Checkout, int Spendable);

    // Khách 3 có giỏ seed; Admin tặng điểm (không tính hạng) để có điểm dùng
    private static async Task<Ready> CheckoutWithPointsAsync(int giftPoints = 2_000)
    {
        var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);

        app.ActAs(1, "Admin");
        await app.RunAsync(sp => Loyalty(sp).AdjustAsync(CustomerId,
            new LoyaltyAdjustmentRequest { Points = giftPoints, CountsForRank = false, Reason = "Điểm test" }));

        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        var checkout = await app.RunAsync(sp => Checkout(sp).CheckoutMyCartAsync());
        return new Ready(app, checkout.CheckoutSessionId, checkout, giftPoints);
    }

    private static Task<CheckoutResultDto> UseAsync(Ready r, int points) =>
        r.App.RunAsync(sp => Checkout(sp).ApplyLoyaltyPointsAsync(r.SessionId, points));

    private static async Task<int> SpendableAsync(AppHarness app) =>
        (await app.RunAsync(sp => Loyalty(sp).GetRedeemOptionsAsync(CustomerId))).SpendablePoints;

    [Fact]
    public async Task Points_reduce_the_order_total_are_spent_at_placement_and_split_over_the_items()
    {
        var r = await CheckoutWithPointsAsync();
        await using var _ = r.App;

        var options = await r.App.RunAsync(sp => Checkout(sp).GetLoyaltyOptionsAsync(r.SessionId));
        var afterDiscounts = r.Checkout.TotalOrderSubtotal - r.Checkout.DiscountOnTotal;
        Assert.Equal((true, r.Spendable, 100, 50, 10, "Sau khuyến mại và voucher"),
            (options.Enabled, options.SpendablePoints, options.PointValue, options.MaxRedeemPercent, options.MinPoints, options.ApplyOrder));
        Assert.Equal(Math.Min(r.Spendable, (int)Math.Floor(Math.Floor(afterDiscounts / 2) / 100)), options.MaxUsablePoints);

        await Assert.ThrowsAsync<BadRequestException>(() => UseAsync(r, 9));                    // dưới tối thiểu
        await Assert.ThrowsAsync<BadRequestException>(() => UseAsync(r, r.Spendable + 1));       // quá số dư

        var points = Math.Min(options.MaxUsablePoints, 1_000);
        var used = await UseAsync(r, points);
        Assert.Equal((points, points * 100m), (used.LoyaltyPointsUsed, used.LoyaltyDiscountAmount));
        Assert.Equal(r.Checkout.TotalPromotionAppliedOrderPrice - points * 100m, used.TotalPromotionAppliedOrderPrice);

        var placed = await r.App.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(r.SessionId.ToString()));
        Assert.Equal(used.TotalPromotionAppliedOrderPrice, placed.TotalAmount);

        await using (var db = r.App.CreateDbContext())
        {
            var order = await db.Orders.AsNoTracking().Include(x => x.OrderItems).SingleAsync(x => x.Id == placed.OrderId);
            Assert.Equal((points, 100, points * 100m), (order.LoyaltyPointsUsed, order.LoyaltyPointValue, order.LoyaltyDiscountAmount));
            Assert.Equal(order.LoyaltyDiscountAmount, order.OrderItems.Sum(x => x.LoyaltyDiscountAmount));   // chia đủ, không lệch đồng nào
            Assert.Equal(order.SubTotal - order.OrderItems.Sum(x => x.ProductDiscountAmount) - order.LoyaltyDiscountAmount,
                order.OrderItems.Sum(OrderItemPricing.PaidProductAmount));
            Assert.Equal(order.TotalAmount, (await db.Payments.AsNoTracking().SingleAsync(x => x.OrderId == order.Id)).Amount);

            var redeem = await db.Set<LoyaltyPointEntry>().AsNoTracking().SingleAsync(x => x.OrderId == order.Id && x.Kind == LoyaltyEntryKind.Redeem);
            Assert.Equal((-points, false), (redeem.Points, redeem.CountsForRank));
        }
        Assert.Equal(r.Spendable - points, await SpendableAsync(r.App));

        // Khách thấy trên chi tiết đơn
        var detail = await r.App.RunAsync(sp => sp.GetRequiredService<IOrderService>().GetMyOrderDetailAsync(placed.OrderId));
        Assert.Equal((points, points * 100m), (detail.LoyaltyPointsUsed, detail.LoyaltyDiscountAmount));
    }

    [Fact]
    public async Task Cancelled_order_returns_the_points_once()
    {
        var r = await CheckoutWithPointsAsync();
        await using var _ = r.App;
        await UseAsync(r, 100);
        var placed = await r.App.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(r.SessionId.ToString()));
        Assert.Equal(r.Spendable - 100, await SpendableAsync(r.App));

        await r.App.RunAsync(sp => sp.GetRequiredService<ICancelRequestService>()
            .CancelOrderRequestAsync(placed.OrderId, new CancelOrderRequestDto { Content = "đổi ý" }));
        await r.App.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        await r.App.RunAsync(sp => Loyalty(sp).ReturnRedeemedAsync(placed.OrderId));   // lặp: không trả 2 lần

        Assert.Equal(r.Spendable, await SpendableAsync(r.App));
        await using var db = r.App.CreateDbContext();
        var returned = await db.Set<LoyaltyPointEntry>().AsNoTracking().SingleAsync(x => x.OrderId == placed.OrderId && x.Kind == LoyaltyEntryKind.RedeemReturn);
        Assert.Equal((100, false), (returned.Points, returned.CountsForRank));
        Assert.True(returned.ExpiresAt >= DateTime.UtcNow.AddDays(6));
    }

    [Fact]
    public async Task Admin_settings_control_redemption_and_changes_before_placement_are_caught()
    {
        var r = await CheckoutWithPointsAsync();
        await using var _ = r.App;
        Task SetAsync(string key, int value)
        {
            r.App.ActAs(1, "Admin");
            return r.App.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>().UpdateAsync(key, value, "test"));
        }

        // Thứ tự áp dụng cố định: không đổi được
        await Assert.ThrowsAsync<BadRequestException>(() => SetAsync(BusinessSettingKeys.LoyaltyRedeemOrder, 1));

        // Tắt chương trình → không dùng điểm được (bỏ dùng điểm vẫn được)
        await SetAsync(BusinessSettingKeys.LoyaltyRedeemEnabled, 0);
        r.App.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => UseAsync(r, 100));
        Assert.Equal(0, (await UseAsync(r, 0)).LoyaltyPointsUsed);

        // Bật lại, khách dùng 100 điểm, Admin đổi giá trị điểm trước khi khách đặt → 400, không trừ điểm
        await SetAsync(BusinessSettingKeys.LoyaltyRedeemEnabled, 1);
        r.App.ActAs(CustomerId, "Customer");
        await UseAsync(r, 100);
        await SetAsync(BusinessSettingKeys.LoyaltyPointValue, 200);
        r.App.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() =>
            r.App.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(r.SessionId.ToString())));
        Assert.Equal(r.Spendable, await SpendableAsync(r.App));

        // Chọn lại theo giá trị mới: 1 điểm = 200đ
        var again = await UseAsync(r, 100);
        Assert.Equal(20_000m, again.LoyaltyDiscountAmount);
    }

    [Fact]
    public async Task Points_cannot_be_spent_twice_by_two_checkouts()
    {
        var r = await CheckoutWithPointsAsync(giftPoints: 100);
        await using var _ = r.App;
        await UseAsync(r, 100);

        // Phiên thứ 2 cũng chọn đủ 100 điểm trước khi phiên 1 đặt
        await r.App.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        var second = await r.App.RunAsync(sp => Checkout(sp).CheckoutMyCartAsync());
        await r.App.RunAsync(sp => Checkout(sp).ApplyLoyaltyPointsAsync(second.CheckoutSessionId, 100));

        await r.App.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(r.SessionId.ToString()));
        await Assert.ThrowsAsync<BadRequestException>(() =>
            r.App.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(second.CheckoutSessionId.ToString())));
        Assert.Equal(0, await SpendableAsync(r.App));
        await using var db = r.App.CreateDbContext();
        Assert.Equal(1, await db.Orders.CountAsync(x => x.UserID == CustomerId && x.LoyaltyPointsUsed > 0));
    }

    [Fact]
    public async Task Expired_points_are_written_off_after_one_reminder()
    {
        var r = await CheckoutWithPointsAsync(giftPoints: 300);
        await using var _ = r.App;
        await using (var db = r.App.CreateDbContext())
        {
            var gift = await db.Set<LoyaltyPointEntry>().SingleAsync(x => x.UserId == CustomerId && x.Kind == LoyaltyEntryKind.Adjustment);
            Assert.NotNull(gift.ExpiresAt);
            gift.ExpiresAt = DateTime.UtcNow.AddDays(3);
            await db.SaveChangesAsync();
        }

        await r.App.RunAsync(sp => Loyalty(sp).ProcessDueAsync());
        await r.App.RunAsync(sp => Loyalty(sp).ProcessDueAsync());
        await r.App.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        await using (var db = r.App.CreateDbContext())
        {
            var reminders = await db.UserNotifications.AsNoTracking().Include(x => x.Notification)
                .CountAsync(x => x.UserId == CustomerId && x.Notification.NotificationType == NotificationTypes.LoyaltyPointsExpiring);
            Assert.Equal(1, reminders);
            (await db.Set<LoyaltyPointEntry>().SingleAsync(x => x.UserId == CustomerId && x.Kind == LoyaltyEntryKind.Adjustment)).ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }

        await r.App.RunAsync(sp => Loyalty(sp).ProcessDueAsync());
        Assert.Equal(0, await SpendableAsync(r.App));
        await using (var db = r.App.CreateDbContext())
        {
            var expire = await db.Set<LoyaltyPointEntry>().AsNoTracking().SingleAsync(x => x.UserId == CustomerId && x.Kind == LoyaltyEntryKind.Expire);
            Assert.Equal((-300, false), (expire.Points, expire.CountsForRank));
        }
    }
}
