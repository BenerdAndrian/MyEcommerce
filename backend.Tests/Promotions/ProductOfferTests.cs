using backend.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Promotions;

// 2026-11-05 (user): sản phẩm đang có khuyến mãi phải hiện cho khách (nhãn trên ảnh, điều kiện + phần thưởng trên trang sản phẩm).
public class ProductOfferTests
{
    private static CreatePromotionDto Promo(string code, Action<CreatePromotionDto>? change = null)
    {
        var dto = new CreatePromotionDto
        {
            PromotionCode = code,
            PromotionName = "KM " + code,
            IsActive = true,
            Priority = 1,
            StartedAt = DateTime.UtcNow.AddDays(-1),
            EndedAt = DateTime.UtcNow.AddDays(3),
            UsageLimit = 10,
            PromotionTargets = [new() { ProductId = 1 }],
            PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.DiscountPercentage, RewardApplicationScope = RewardApplicationScope.PerUnit, Value = 10 }]
        };
        change?.Invoke(dto);
        return dto;
    }

    [Fact]
    public async Task Offers_list_running_automatic_promotions_of_each_product_with_conditions_and_gift_names()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        var create = (CreatePromotionDto dto) => app.RunAsync(sp => sp.GetRequiredService<IPromotionService>().CreatePromotion(dto));
        await create(Promo("PCT"));
        await create(Promo("GIFT", x =>
        {
            x.PromotionRules = [new() { PromotionRuleType = PromotionRuleType.Quantity, PromotionOperator = PromotionOperator.GreaterThanOrEqual, Value = 5 }];
            x.PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.Gifting, GiftMode = GiftMode.AnyVariantOfProduct, ProductId = 2, Quantity = 1, GiftRepeatPerMultiple = true }];
        }));
        await create(Promo("ONEVAR", x => x.PromotionTargets = [new() { ProductVariantId = 2 }]));
        await create(Promo("SHIP", x =>
        {
            x.PromotionTargets = [];
            x.PromotionRules = [new() { PromotionRuleType = PromotionRuleType.OrderSubTotal, PromotionOperator = PromotionOperator.GreaterThanOrEqual, Value = 100_000 }];
            x.PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.FreeShipping }];
        }));
        await create(Promo("CODE", x => x.IsUserAppliedPromotion = true));     // cần mã → không hiện
        await create(Promo("OFF", x => x.IsActive = false));                  // tắt → không hiện
        await create(Promo("OTHER", x => x.PromotionTargets = [new() { ProductId = 2 }]));
        app.CurrentUser.Anonymous = true;

        var offers = (await app.RunAsync(sp => sp.GetRequiredService<IProductOfferService>().ForProductsAsync([1])))
            .Single().Offers.ToDictionary(x => x.Name);

        Assert.Equal(["KM GIFT", "KM ONEVAR", "KM PCT", "KM SHIP"], offers.Keys.Order());
        Assert.Equal(("product", (decimal?)10), (offers["KM PCT"].Scope, offers["KM PCT"].Rewards.Single().Value));
        var gift = offers["KM GIFT"];
        Assert.Equal((PromotionRuleType.Quantity, 5m), (gift.Conditions.Single().Type, gift.Conditions.Single().Value));
        Assert.False(string.IsNullOrEmpty(gift.Rewards.Single().GiftName));
        Assert.True(gift.Rewards.Single().GiftRepeatPerMultiple);
        Assert.Equal([2], offers["KM ONEVAR"].VariantIds!);
        Assert.Equal("order", offers["KM SHIP"].Scope);
    }

    [Fact]
    public async Task Offers_endpoint_is_public()
    {
        await using var app = await AppHarness.StartHttpAsync();
        app.CurrentUser.Anonymous = true;
        var response = await app.Http.GetAsync("api/promotions/product-offers?productIds=1&productIds=2");
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
    }
}
