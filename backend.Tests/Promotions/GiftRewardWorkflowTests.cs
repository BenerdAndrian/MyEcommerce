using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Promotions;

// 2026-11-05 (user, Mì SiuKay): quà tặng không hiện / không áp. Quyết định:
// - quà theo bội số khi bật (mua 5 tặng 1 → mua 10 tặng 2);
// - quà "cùng phiên bản khách mua", hết hàng → phiên bản khác của cùng sản phẩm, không còn → không tặng;
// - quà theo sản phẩm (không chọn phiên bản) = phiên bản nào còn hàng cũng được;
// - checkout hiện tên / ảnh / phiên bản quà, cả quà cấp đơn.
public class GiftRewardWorkflowTests
{
    private const int CustomerId = 3;
    private const int Product = 1;      // seed: variant 1 (kho 1, 50) và 2 (kho 1, 30)
    private const int Bought = 1;
    private const int Sibling = 2;
    private const int OtherProduct = 2; // seed: variant 3, 4 ở kho 2

    private static ICheckoutService Checkout(IServiceProvider sp) => sp.GetRequiredService<ICheckoutService>();

    private static CreatePromotionDto Promo(string code, CreatePromotionRewardDto gift, bool withTarget = true, PromotionRuleType rule = PromotionRuleType.Quantity, decimal threshold = 5) => new()
    {
        PromotionCode = code,
        PromotionName = "Quà " + code,
        IsActive = true,
        Priority = 1,
        StartedAt = DateTime.UtcNow.AddDays(-1),
        EndedAt = DateTime.UtcNow.AddDays(3),
        UsageLimit = 100,
        PromotionRules = [new() { PromotionRuleType = rule, PromotionOperator = PromotionOperator.GreaterThanOrEqual, Value = threshold }],
        PromotionTargets = withTarget ? [new() { ProductId = Product }] : [],
        PromotionRewards = [gift]
    };

    private static CreatePromotionRewardDto Gift(GiftMode mode, int quantity = 1, bool repeat = false, int? productId = null, int? variantId = null) => new()
    {
        PromotionRewardTypes = PromotionRewardTypes.Gifting,
        GiftMode = mode,
        GiftRepeatPerMultiple = repeat,
        Quantity = quantity,
        ProductId = productId,
        ProductVariantId = variantId
    };

    private static async Task<AppHarness> SetupAsync(params CreatePromotionDto[] promotions)
    {
        var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);
        app.ActAs(1, "Admin");
        foreach (var promotion in promotions)
            await app.RunAsync(sp => sp.GetRequiredService<IPromotionService>().CreatePromotion(promotion));
        app.ActAs(CustomerId, "Customer");
        return app;
    }

    private static Task SetStockAsync(AppHarness app, int variantId, int onHand) =>
        app.RunAsync(async sp =>
        {
            var db = sp.GetRequiredService<ef.StoreDbContext>();
            await db.Set<es.Stock>().Where(x => x.ProductVariantID == variantId)
                .ExecuteUpdateAsync(x => x.SetProperty(s => s.OnHand, onHand).SetProperty(s => s.ReservedQuantity, 0));
        });

    [Fact]
    public async Task Same_variant_gift_repeats_per_multiple_shows_its_details_and_is_reserved_with_the_order()
    {
        await using var app = await SetupAsync(Promo("SAME", Gift(GiftMode.SamePurchasedVariant, repeat: true)));

        var checkout = await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(Bought, new CheckoutItemDto { Quantity = 12 }));

        var gift = Assert.Single(Assert.Single(checkout.CheckoutItems).CheckoutItemGifted!);
        Assert.Equal((Bought, 2, true), (gift.ProductVariantId, gift.Quantity, gift.IsAvailable));   // 12 / 5 → 2
        Assert.Equal("Đen · 128GB", gift.VariantLabel);
        Assert.False(string.IsNullOrEmpty(gift.ProductName));
        Assert.Equal("Quà SAME", gift.PromotionName);

        int reservedBefore;
        await using (var before = app.CreateDbContext())
            reservedBefore = (await before.Set<es.Stock>().SingleAsync(x => x.ProductVariantID == Bought && x.WarehouseID == 1)).ReservedQuantity;
        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));
        await using var db = app.CreateDbContext();
        var giftLine = await db.Set<es.OrderItem>().SingleAsync(x => x.OrderID == placed.OrderId && x.IsGift);
        Assert.Equal((Bought, 2, 0m), (giftLine.ProductVariantID, giftLine.Quantity, giftLine.UnitPrice));
        // giữ 12 cái mua + 2 cái quà
        Assert.Equal(reservedBefore + 14, (await db.Set<es.Stock>().SingleAsync(x => x.ProductVariantID == Bought && x.WarehouseID == 1)).ReservedQuantity);
    }

    [Fact]
    public async Task Same_variant_gift_switches_to_another_variant_when_sold_out_and_is_dropped_when_none_is_left()
    {
        await using var app = await SetupAsync(Promo("SWAP", Gift(GiftMode.SamePurchasedVariant)));
        await SetStockAsync(app, Bought, 5);   // khách mua hết 5 cái → không còn để tặng cùng phiên bản

        var checkout = await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(Bought, new CheckoutItemDto { Quantity = 5 }));
        var gift = Assert.Single(Assert.Single(checkout.CheckoutItems).CheckoutItemGifted!);
        Assert.Equal((Sibling, true), (gift.ProductVariantId, gift.IsAvailable));

        await SetStockAsync(app, Sibling, 0);
        checkout = await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(Bought, new CheckoutItemDto { Quantity = 5 }));
        gift = Assert.Single(Assert.Single(checkout.CheckoutItems).CheckoutItemGifted!);
        Assert.False(gift.IsAvailable);
        Assert.Equal(GiftAvailability.OutOfStockNote, gift.Note);
    }

    [Fact]
    public async Task Product_gift_without_a_variant_picks_one_in_stock_and_order_level_gifts_show_at_checkout()
    {
        await using var app = await SetupAsync(Promo(
            "ANY", Gift(GiftMode.AnyVariantOfProduct, productId: OtherProduct), withTarget: false, rule: PromotionRuleType.OrderSubTotal, threshold: 1000));
        await SetStockAsync(app, 3, 0);

        var checkout = await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(Bought, new CheckoutItemDto { Quantity = 1 }));

        // Trước đây quà cấp đơn đọc OrderRewards (engine không điền) → không bao giờ hiện ở checkout
        var gift = Assert.Single(checkout.OrderGifted);
        Assert.Equal((4, true, "Quà ANY"), (gift.ProductVariantId, gift.IsAvailable, gift.PromotionName));
    }

    [Fact]
    public async Task Fixed_gift_on_a_product_target_is_given_once_not_once_per_variant_bought()
    {
        await using var app = await SetupAsync(Promo("ONCE", Gift(GiftMode.FixedVariant, variantId: 3), threshold: 2));
        // Giỏ seed của khách: dòng 1 = variant 1 × 2; thêm variant 2 × 1 → 2 phiên bản cùng sản phẩm, đủ điều kiện ≥ 2
        int siblingLine;
        await using (var db = app.CreateDbContext())
        {
            var line = new es.CartItem { CartID = 1, ProductVariantID = Sibling, Quantity = 1 };
            db.Add(line);
            await db.SaveChangesAsync();
            siblingLine = line.Id;
        }
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, siblingLine], []));
        var checkout = await app.RunAsync(sp => Checkout(sp).CheckoutMyCartAsync());

        var gifts = checkout.CheckoutItems.SelectMany(x => x.CheckoutItemGifted).ToList();
        Assert.Equal((3, 1), (Assert.Single(gifts).ProductVariantId, gifts[0].Quantity));
    }

    [Fact]
    public async Task Gift_modes_are_validated_on_create()
    {
        await using var app = await SetupAsync();
        app.ActAs(1, "Admin");
        var service = (IServiceProvider sp) => sp.GetRequiredService<IPromotionService>();

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => service(sp).CreatePromotion(
            Promo("V1", Gift(GiftMode.SamePurchasedVariant), withTarget: false, rule: PromotionRuleType.OrderSubTotal))));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => service(sp).CreatePromotion(
            Promo("V2", Gift(GiftMode.AnyVariantOfProduct)))));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => service(sp).CreatePromotion(
            Promo("V3", Gift(GiftMode.FixedVariant, productId: OtherProduct)))));

        var any = await app.RunAsync(sp => service(sp).CreatePromotion(Promo("V4", Gift(GiftMode.AnyVariantOfProduct, productId: OtherProduct, repeat: true))));
        await using var db = app.CreateDbContext();
        var reward = await db.Set<es.PromotionReward>().SingleAsync(x => x.PromotionId == any.PromotionId);
        Assert.Equal((GiftMode.AnyVariantOfProduct, true, (int?)OtherProduct, (int?)null), (reward.GiftMode, reward.GiftRepeatPerMultiple, reward.ProductId, reward.ProductVariantId));
    }

    [Fact]
    public void Gift_rules_multiple_distribution_and_variant_choice()
    {
        Assert.Equal(2, GiftRewardRules.Multiple([(PromotionRuleType.Quantity, PromotionOperator.GreaterThanOrEqual, 5, 12)]));
        Assert.Equal(2, GiftRewardRules.Multiple([(PromotionRuleType.Quantity, PromotionOperator.GreaterThan, 4, 10)]));   // > 4 = ≥ 5
        Assert.Equal(1, GiftRewardRules.Multiple([(PromotionRuleType.Quantity, PromotionOperator.GreaterThanOrEqual, 5, 10),
                                                  (PromotionRuleType.OrderSubTotal, PromotionOperator.GreaterThanOrEqual, 100_000, 150_000)]));
        Assert.Equal(1, GiftRewardRules.Multiple([(PromotionRuleType.UserRank, PromotionOperator.GreaterThanOrEqual, 1, 3)]));

        Assert.Equal([(7, 1), (8, 1)], GiftRewardRules.Distribute(2, [(7, 5), (8, 5)]));
        Assert.Equal([(7, 1)], GiftRewardRules.Distribute(1, [(7, 3), (8, 2)]));
        Assert.Empty(GiftRewardRules.Distribute(0, [(7, 3)]));

        var free = new Dictionary<int, int> { [7] = 0, [8] = 3, [9] = 5 };
        Assert.Equal(9, GiftRewardRules.ChooseVariant(7, allowSubstitute: true, free, 2));
        Assert.Null(GiftRewardRules.ChooseVariant(7, allowSubstitute: false, free, 2));
        Assert.Equal(8, GiftRewardRules.ChooseVariant(8, allowSubstitute: true, free, 3));
        Assert.Null(GiftRewardRules.ChooseVariant(null, allowSubstitute: true, free, 6));
    }
}
