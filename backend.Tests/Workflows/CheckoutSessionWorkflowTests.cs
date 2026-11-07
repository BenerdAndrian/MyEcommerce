using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Thao tác trên phiên checkout đã tạo (s15e coverage: CheckoutService 66 %): mua ngay, đổi phương thức ship, đổi
// phương thức thanh toán (COD tắt, không tồn tại), đổi địa chỉ (địa chỉ người khác 403), áp / gỡ coupon theo mã,
// phiên của người khác. Seed: customer 3, cart 1 (variant 1 x2, variant 5 x1, kho 1); rate giả 5 / 12 USD.
public class CheckoutSessionWorkflowTests
{
    private const int CustomerId = 3;
    private const int OtherCustomerId = 2;

    private static ICheckoutService Checkout(IServiceProvider sp) => sp.GetRequiredService<ICheckoutService>();

    private static async Task<(AppHarness App, CheckoutResultDto Checkout)> CartCheckoutAsync()
    {
        var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);
        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        return (app, await app.RunAsync(sp => Checkout(sp).CheckoutMyCartAsync()));
    }

    [Fact]
    public async Task Changing_the_shipping_method_reprices_and_unknown_methods_are_refused()
    {
        var (app, checkout) = await CartCheckoutAsync();
        await using var _ = app;

        var shipment = checkout.Shipments.First();
        var other = shipment.ShippingMethods.FirstOrDefault(x => !x.IsSelected);
        Assert.NotNull(other);   // fixture: kho có nhiều phương thức, carrier giả trả 2 rate

        var changed = await app.RunAsync(sp => Checkout(sp).ChangeShippingMethodAsync(checkout.CheckoutSessionId,
            new ChangeCheckoutShippingMethodRequest { ProductVariantId = shipment.ProductVariantId, Method = other!.Method }));
        var selected = changed.Shipments.Single(x => x.ProductVariantId == shipment.ProductVariantId).ShippingMethods.Single(x => x.IsSelected);
        Assert.Equal(other.Method, selected.Method);

        // Lưu vào phiên: đọc lại thấy lựa chọn mới
        var reloaded = await app.RunAsync(sp => Checkout(sp).GetCheckoutAsync(checkout.CheckoutSessionId));
        Assert.Equal(other.Method, reloaded.Shipments.Single(x => x.ProductVariantId == shipment.ProductVariantId).ShippingMethods.Single(x => x.IsSelected).Method);
        Assert.Equal(changed.TotalShippingFee, reloaded.TotalShippingFee);

        var unavailable = Enum.GetValues<ShippingMethodType>().FirstOrDefault(m => shipment.ShippingMethods.All(x => x.Method != m));
        if (shipment.ShippingMethods.Any(x => x.Method != unavailable))
        {
            await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Checkout(sp).ChangeShippingMethodAsync(checkout.CheckoutSessionId,
                new ChangeCheckoutShippingMethodRequest { ProductVariantId = shipment.ProductVariantId, Method = unavailable })));
        }
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Checkout(sp).ChangeShippingMethodAsync(checkout.CheckoutSessionId,
            new ChangeCheckoutShippingMethodRequest { ProductVariantId = 999999, Method = other.Method })));
    }

    [Fact]
    public async Task Payment_method_must_exist_be_active_and_cod_follows_the_policy()
    {
        var (app, checkout) = await CartCheckoutAsync();
        await using var _ = app;

        var cod = checkout.PaymentMethods.Single(x => x.Code == "COD");
        var vnpay = checkout.PaymentMethods.Single(x => x.Code == "VNPAY");
        // Phương thức shop đã tắt (MoMo trong seed) không hiện cho khách; tên COD hiển thị tiếng Việt (2026-11-07)
        Assert.DoesNotContain(checkout.PaymentMethods, x => x.Code == "MOMO");
        Assert.Equal("Thanh toán khi nhận hàng (COD)", cod.Name);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Checkout(sp).ChangePaymentMethodAsync(checkout.CheckoutSessionId, cod.PaymentMethodId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Checkout(sp).ChangePaymentMethodAsync(checkout.CheckoutSessionId, 999999)));

        await using (var db = app.CreateDbContext())
        {
            var method = await db.Set<es.PaymentMethods>().SingleAsync(x => x.Id == vnpay.PaymentMethodId);
            method.isActive = false;
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Checkout(sp).ChangePaymentMethodAsync(checkout.CheckoutSessionId, vnpay.PaymentMethodId)));

        await using (var db = app.CreateDbContext())
        {
            var method = await db.Set<es.PaymentMethods>().SingleAsync(x => x.Id == vnpay.PaymentMethodId);
            method.isActive = true;
            await db.SaveChangesAsync();
        }
        var changed = await app.RunAsync(sp => Checkout(sp).ChangePaymentMethodAsync(checkout.CheckoutSessionId, vnpay.PaymentMethodId));
        Assert.Equal(vnpay.PaymentMethodId, changed.PaymentMethodId);
    }

    [Fact]
    public async Task Address_change_requotes_and_another_customers_address_is_forbidden()
    {
        var (app, checkout) = await CartCheckoutAsync();
        await using var _ = app;
        var requestsBefore = app.Carrier.RateRequests.Count;

        int othersAddressId;
        await using (var db = app.CreateDbContext())
        {
            // Địa chỉ của khách khác: bản sao địa chỉ khách này (seed chỉ có địa chỉ của customer 3)
            var copy = await db.Set<UserAddress>().AsNoTracking().FirstAsync(x => x.Id == checkout.UserAddress.AddressID);
            copy.Id = 0;
            copy.UserId = OtherCustomerId;
            copy.IsDefault = false;
            db.Set<UserAddress>().Add(copy);
            await db.SaveChangesAsync();
            othersAddressId = copy.Id;
        }

        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Checkout(sp).ChangeAddressAsync(checkout.CheckoutSessionId, othersAddressId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Checkout(sp).ChangeAddressAsync(checkout.CheckoutSessionId, 999999)));

        var same = await app.RunAsync(sp => Checkout(sp).ChangeAddressAsync(checkout.CheckoutSessionId, checkout.UserAddress.AddressID));
        Assert.Equal(checkout.UserAddress.AddressID, same.UserAddress.AddressID);
        Assert.True(app.Carrier.RateRequests.Count > requestsBefore);   // kho / parcel / rate tính lại
        Assert.Equal(checkout.TotalShippingFee, same.TotalShippingFee);
    }

    [Fact]
    public async Task Coupon_is_applied_by_code_once_and_removed_and_requests_must_name_one_code()
    {
        var (app, checkout) = await CartCheckoutAsync();
        await using var _ = app;

        app.ActAs(1, "Admin");
        var start = DateTime.UtcNow.AddDays(-1);
        var end = DateTime.UtcNow.AddDays(3);
        var promotion = await app.RunAsync(sp => sp.GetRequiredService<IPromotionService>().CreatePromotion(new CreatePromotionDto
        {
            PromotionCode = "CHK5K", PromotionName = "Giảm 5k checkout", IsUserAppliedPromotion = true, IsActive = true, Priority = 1,
            StartedAt = start, EndedAt = end, UsageLimit = 10,
            PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.DiscountFixedPrice, RewardApplicationScope = RewardApplicationScope.Total, Value = 5000 }]
        }));
        await app.RunAsync(sp => sp.GetRequiredService<ICouponService>().CreateCoupon(new CreateCouponDto
            { PromotionId = promotion.PromotionId, Code = "CHK5K", UsageLimit = 10, StartedAt = start, EndedAt = end }));
        app.ActAs(CustomerId, "Customer");

        var applied = await app.RunAsync(sp => Checkout(sp).ApplyPromotionAsync(checkout.CheckoutSessionId, new PromotionImplementation { CouponCode = "chk5k" }));
        Assert.Equal(checkout.TotalPromotionAppliedOrderPrice - 5000, applied.TotalPromotionAppliedOrderPrice);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Checkout(sp).ApplyPromotionAsync(checkout.CheckoutSessionId, new PromotionImplementation { CouponCode = "CHK5K" })));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Checkout(sp).ApplyPromotionAsync(checkout.CheckoutSessionId, new PromotionImplementation { CouponCode = "KHONGCO" })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Checkout(sp).ApplyPromotionAsync(checkout.CheckoutSessionId, new PromotionImplementation())));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Checkout(sp).ApplyPromotionAsync(checkout.CheckoutSessionId, new PromotionImplementation { VoucherId = 1, CouponId = 1 })));

        var removed = await app.RunAsync(sp => Checkout(sp).RemovePromotionAsync(checkout.CheckoutSessionId, new PromotionImplementation { CouponCode = "CHK5K" }));
        Assert.Equal(checkout.TotalPromotionAppliedOrderPrice, removed.TotalPromotionAppliedOrderPrice);
    }

    // s15s: mã hợp lệ nhưng đơn chưa đủ điều kiện (đơn từ 1 tỷ) → 400 kèm lý do, không lưu vào phiên (trước: 200, không giảm gì)
    [Fact]
    public async Task Coupon_whose_conditions_the_order_does_not_meet_is_refused_with_a_reason()
    {
        var (app, checkout) = await CartCheckoutAsync();
        await using var _ = app;

        app.ActAs(1, "Admin");
        var start = DateTime.UtcNow.AddDays(-1);
        var end = DateTime.UtcNow.AddDays(3);
        var promotion = await app.RunAsync(sp => sp.GetRequiredService<IPromotionService>().CreatePromotion(new CreatePromotionDto
        {
            PromotionCode = "BIG1B", PromotionName = "Giảm 50k đơn từ 1 tỷ", IsUserAppliedPromotion = true, IsActive = true, Priority = 1,
            StartedAt = start, EndedAt = end, UsageLimit = 10,
            PromotionRules = [new() { PromotionRuleType = PromotionRuleType.OrderSubTotal, PromotionOperator = PromotionOperator.GreaterThanOrEqual, Value = 1_000_000_000m }],
            PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.DiscountFixedPrice, RewardApplicationScope = RewardApplicationScope.Total, Value = 50000 }]
        }));
        await app.RunAsync(sp => sp.GetRequiredService<ICouponService>().CreateCoupon(new CreateCouponDto
            { PromotionId = promotion.PromotionId, Code = "BIG1B", UsageLimit = 10, StartedAt = start, EndedAt = end }));
        app.ActAs(CustomerId, "Customer");

        var error = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp =>
            Checkout(sp).ApplyPromotionAsync(checkout.CheckoutSessionId, new PromotionImplementation { CouponCode = "BIG1B" })));
        Assert.Equal(PromotionApplyRules.NotEligibleMessage, error.Message);
        var session = await app.RunAsync(sp => Checkout(sp).GetCheckoutAsync(checkout.CheckoutSessionId));
        Assert.Equal(checkout.TotalPromotionAppliedOrderPrice, session.TotalPromotionAppliedOrderPrice);
    }

    // s15s: 2 mã không cộng dồn cùng nhắm 1 sản phẩm → mã thứ 2 bị từ chối với lý do xung đột của engine
    // (trước: PromotionId của kết quả xung đột luôn 0 → không ai biết mã nào bị loại)
    [Fact]
    public async Task Second_non_stackable_coupon_on_the_same_item_is_refused_with_the_conflict_reason()
    {
        var (app, checkout) = await CartCheckoutAsync();
        await using var _ = app;
        var variantId = checkout.CheckoutItems.First().ProductVariantId;

        app.ActAs(1, "Admin");
        var start = DateTime.UtcNow.AddDays(-1);
        var end = DateTime.UtcNow.AddDays(3);
        foreach (var (code, priority) in new[] { ("ONLYA", 2), ("ONLYB", 1) })
        {
            var promotion = await app.RunAsync(sp => sp.GetRequiredService<IPromotionService>().CreatePromotion(new CreatePromotionDto
            {
                PromotionCode = code, PromotionName = $"Giảm {code}", IsUserAppliedPromotion = true, IsActive = true, IsStackable = false,
                Priority = priority, StartedAt = start, EndedAt = end, UsageLimit = 10,
                PromotionTargets = [new() { ProductVariantId = variantId }],
                PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.DiscountFixedPrice, RewardApplicationScope = RewardApplicationScope.Total, Value = 1000 }]
            }));
            await app.RunAsync(sp => sp.GetRequiredService<ICouponService>().CreateCoupon(new CreateCouponDto
                { PromotionId = promotion.PromotionId, Code = code, UsageLimit = 10, StartedAt = start, EndedAt = end }));
        }
        app.ActAs(CustomerId, "Customer");

        await app.RunAsync(sp => Checkout(sp).ApplyPromotionAsync(checkout.CheckoutSessionId, new PromotionImplementation { CouponCode = "ONLYA" }));
        var error = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp =>
            Checkout(sp).ApplyPromotionAsync(checkout.CheckoutSessionId, new PromotionImplementation { CouponCode = "ONLYB" })));
        Assert.NotEqual(PromotionApplyRules.NotEligibleMessage, error.Message);
    }

    [Fact]
    public void Not_applied_reason_rule()
    {
        Assert.Null(PromotionApplyRules.NotAppliedReason(null, [], []));
        Assert.Null(PromotionApplyRules.NotAppliedReason(5, [5], []));
        Assert.Equal(PromotionApplyRules.NotEligibleMessage, PromotionApplyRules.NotAppliedReason(5, [1], []));
        Assert.Equal("Xung đột", PromotionApplyRules.NotAppliedReason(5, [1], [new PromotionConflictResult { PromotionId = 5, Reason = "Xung đột" }]));
    }

    [Fact]
    public async Task Buy_now_validates_the_item_and_sessions_are_private_per_customer()
    {
        var (app, checkout) = await CartCheckoutAsync();
        await using var _ = app;

        var buyNow = await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(1, new CheckoutItemDto { Quantity = 1 }));
        var item = Assert.Single(buyNow.CheckoutItems);
        Assert.Equal((1, 1), (item.ProductVariantId, item.Quantity));
        Assert.True(buyNow.TotalShippingFee > 0);

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(1, new CheckoutItemDto { Quantity = 0 })));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(999999, new CheckoutItemDto { Quantity = 1 })));
        await using (var db = app.CreateDbContext())
        {
            var variant = await db.Set<ProductVariants>().SingleAsync(x => x.Id == 1);
            variant.IsActive = false;
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(1, new CheckoutItemDto { Quantity = 1 })));

        // Phiên được lưu theo user: người khác không đọc / sửa được
        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Checkout(sp).GetCheckoutAsync(checkout.CheckoutSessionId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Checkout(sp).ChangeShippingInsuranceAsync(checkout.CheckoutSessionId, true)));
    }
}
