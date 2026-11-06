using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Promotions;

// 2026-11-06 (user): hàng "chỉ làm quà" (ProductType.Gift) bị chặn bán ở mọi kênh, kể cả khi đang bật;
// hàng bán (Regular) bán bình thường và vẫn làm quà được. Quà luôn được giữ tồn cùng đơn.
public class GiftOnlyProductTests
{
    private const int CustomerId = 3;
    private const int BoughtProduct = 1;  // seed: variant 1 (kho 1)
    private const int GiftProduct = 2;    // seed: variant 3, 4 (kho 2)
    private const int GiftVariant = 3;

    private static async Task<AppHarness> SetupAsync()
    {
        var app = new AppHarness();
        await using (var db = app.CreateDbContext())
        {
            await TestFixtures.AddShippingConfigAsync(db);
            await db.Set<ef.Product>().Where(x => x.Id == GiftProduct)
                .ExecuteUpdateAsync(x => x.SetProperty(p => p.ProductType, ProductType.Gift).SetProperty(p => p.IsActive, true));
            // Quà phải có ở kho giao đơn (kho 1) mới tặng được
            db.Add(new es.Stock { WarehouseID = 1, ProductVariantID = GiftVariant, OnHand = 5, ReservedQuantity = 0 });
            await db.SaveChangesAsync();
        }
        app.ActAs(CustomerId, "Customer");
        return app;
    }

    [Fact]
    public async Task Gift_only_product_is_hidden_and_cannot_be_bought_even_when_active()
    {
        await using var app = await SetupAsync();

        var page = await app.RunAsync(sp => sp.GetRequiredService<IProductService>().GetProductsAsync(new ProductQueryDto { PageSize = 100 }));
        Assert.DoesNotContain(page.Items, x => x.ProductID == GiftProduct);
        Assert.Contains(page.Items, x => x.ProductID == BoughtProduct);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            app.RunAsync(sp => sp.GetRequiredService<IProductService>().GetProductById(GiftProduct)));
        await Assert.ThrowsAnyAsync<Exception>(() =>
            app.RunAsync(sp => sp.GetRequiredService<ICartService>().AddItemToCartAsync(new AddToCartDto { ProductVariantId = GiftVariant, Quantity = 1 })));
        await Assert.ThrowsAnyAsync<Exception>(() =>
            app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutItemAsync(GiftVariant, new CheckoutItemDto { Quantity = 1 })));

        // Admin vẫn thấy để quản lý
        app.ActAs(1, "Admin");
        Assert.Equal(GiftProduct, (await app.RunAsync(sp => sp.GetRequiredService<IProductService>().GetProductById(GiftProduct))).ProductID);
    }

    [Fact]
    public async Task Gift_only_product_is_still_given_as_a_gift_and_reserved_with_the_order()
    {
        await using var app = await SetupAsync();
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IPromotionService>().CreatePromotion(new CreatePromotionDto
        {
            PromotionCode = "GIFTONLY",
            PromotionName = "Tặng móc khóa",
            IsActive = true,
            Priority = 1,
            StartedAt = DateTime.UtcNow.AddDays(-1),
            EndedAt = DateTime.UtcNow.AddDays(3),
            UsageLimit = 100,
            PromotionRules = [new() { PromotionRuleType = PromotionRuleType.Quantity, PromotionOperator = PromotionOperator.GreaterThanOrEqual, Value = 1 }],
            PromotionTargets = [new() { ProductId = BoughtProduct }],
            PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.Gifting, GiftMode = GiftMode.FixedVariant, ProductVariantId = GiftVariant, Quantity = 1 }]
        }));
        app.ActAs(CustomerId, "Customer");

        var checkout = await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutItemAsync(1, new CheckoutItemDto { Quantity = 2 }));
        var gift = Assert.Single(Assert.Single(checkout.CheckoutItems).CheckoutItemGifted!);
        Assert.Equal((GiftVariant, 1, true), (gift.ProductVariantId, gift.Quantity, gift.IsAvailable));

        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));
        await using var db = app.CreateDbContext();
        var giftLine = await db.Set<es.OrderItem>().SingleAsync(x => x.OrderID == placed.OrderId && x.IsGift);
        Assert.Equal((GiftVariant, 1, 0m), (giftLine.ProductVariantID, giftLine.Quantity, giftLine.UnitPrice));
        var stock = await db.Set<es.Stock>().SingleAsync(x => x.ProductVariantID == GiftVariant && x.WarehouseID == 1);
        Assert.Equal(1, stock.ReservedQuantity);
    }
}
