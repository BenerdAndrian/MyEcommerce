using es;

namespace backend.Tests.Pricing;

public class CheckoutPricingTests
{
    private static PromotionEvaluationResultDto ShippingReward(
        int variantId,
        PromotionRewardTypes type,
        decimal amount)
    {
        return new PromotionEvaluationResultDto
        {
            Items =
            [
                new PromotionItemEvaluateResultDto
                {
                    ProductVariantId = variantId,
                    Promotions =
                    [
                        new PromotionResultDto
                        {
                            PromotionId = 1,
                            PromotionName = "ship",
                            Rewards = [new PromotionRewardResultDto { RewardType = type, DiscountAmount = amount }]
                        }
                    ]
                }
            ]
        };
    }

    [Fact]
    public void Percentage_shipping_reward_is_rounded_to_whole_vnd()
    {
        var methods = new List<ItemShippingMethodDto>
        {
            new() { Method = ShippingMethodType.Economy, TotalShippingFee = 33_333m, Currency = "VND" }
        };

        CheckoutPricing.ApplyShippingPromotions(
            10,
            methods,
            ShippingReward(10, PromotionRewardTypes.DiscountPercentageOnShipping, 15m));

        // 33 333 * 0.85 = 28 333.05
        Assert.Equal(28_333m, methods[0].TotalPromotionAppliedShippingFee);
    }

    [Fact]
    public void Shipping_reward_never_goes_below_zero()
    {
        var methods = new List<ItemShippingMethodDto>
        {
            new() { Method = ShippingMethodType.Economy, TotalShippingFee = 20_000m, Currency = "VND" }
        };

        CheckoutPricing.ApplyShippingPromotions(
            10,
            methods,
            ShippingReward(10, PromotionRewardTypes.DiscountFixedPriceOnShipping, 50_000m));

        Assert.Equal(0m, methods[0].TotalPromotionAppliedShippingFee);
    }

    [Fact]
    public void Selected_fee_and_discount_sum_over_items()
    {
        var item1 = new List<ItemShippingMethodDto>
        {
            new() { Method = ShippingMethodType.Economy, TotalShippingFee = 15_000m, TotalPromotionAppliedShippingFee = 10_000m, IsSelected = true },
            new() { Method = ShippingMethodType.Fastest, TotalShippingFee = 40_000m, TotalPromotionAppliedShippingFee = 40_000m }
        };
        var item2 = new List<ItemShippingMethodDto>
        {
            new() { Method = ShippingMethodType.Economy, TotalShippingFee = 35_000m, TotalPromotionAppliedShippingFee = 35_000m, IsSelected = true }
        };

        var (fee, discount) = CheckoutPricing.CalculateSelectedShippingFee([(1, item1), (2, item2)], null, "VND");

        Assert.Equal(50_000m, fee);
        Assert.Equal(5_000m, discount);
    }

    [Fact]
    public void Order_total_is_rounded_and_never_negative()
    {
        Assert.Equal(
            1_034_568m,
            CheckoutPricing.CalculateOrderTotal(1_000_000m, CheckoutPricing.RoundDiscount(15_432.4m, "VND"), 0m, 0m, 50_000m, 0m, "VND"));

        Assert.Equal(
            10_000m,
            CheckoutPricing.CalculateOrderTotal(100_000m, 200_000m, 0m, 0m, 30_000m, 20_000m, "VND"));

        // s15q: điểm trừ sau khuyến mại, chỉ vào tiền hàng (không âm, không trừ phí ship)
        Assert.Equal(40_000m, CheckoutPricing.CalculateOrderTotal(100_000m, 30_000m, 0m, 50_000m, 30_000m, 10_000m, "VND"));
        Assert.Equal(20_000m, CheckoutPricing.CalculateOrderTotal(100_000m, 30_000m, 0m, 90_000m, 30_000m, 10_000m, "VND"));

        // s15r: add-on cộng nguyên giá (không khuyến mại), điểm trừ được cả phần add-on, không âm
        Assert.Equal(115_000m, CheckoutPricing.CalculateOrderTotal(100_000m, 30_000m, 25_000m, 0m, 30_000m, 10_000m, "VND"));
        Assert.Equal(20_000m, CheckoutPricing.CalculateOrderTotal(100_000m, 200_000m, 25_000m, 90_000m, 30_000m, 10_000m, "VND"));
        Assert.Equal(25_000m, CheckoutPricing.GoodsAmount(100_000m, 200_000m, 25_000m));
    }

    [Fact]
    public void Discount_rounding_is_away_from_zero_at_half()
    {
        Assert.Equal(1_001m, CheckoutPricing.RoundDiscount(1_000.5m, "VND"));
        Assert.Equal(0m, CheckoutPricing.RoundDiscount(-5m, "VND"));
    }
}
