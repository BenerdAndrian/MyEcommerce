using es;

namespace backend.Tests.Pricing;

// Policy 5.2 (freeship cấp đơn phân bổ theo phí ship gốc) + policy 6 (hoàn theo giá thực trả)
public class OrderPromotionAllocationTests
{
    private static PromotionRewardResultDto ShipReward(PromotionRewardTypes type, decimal? value = null, decimal? max = null) =>
        new()
        {
            RewardType = type,
            ShippingPromotion = new ShippingPromotion
            {
                IsFreeShipping = type == PromotionRewardTypes.FreeShipping,
                DiscountOnShippingFee = value,
                MaxDiscountShippingFee = max
            }
        };

    private static PromotionEvaluationResultDto OrderLevel(params PromotionRewardResultDto[] rewards) =>
        new()
        {
            Order = new OrderPromotionEvaluateResultDto
            {
                Promotions = [new PromotionResultDto { PromotionId = 9, PromotionName = "ship đơn", Rewards = rewards.ToList() }]
            }
        };

    private static (int, List<ItemShippingMethodDto>) Item(int variantId, decimal fee, decimal? afterItemReward = null) =>
        (variantId,
        [
            new ItemShippingMethodDto
            {
                Method = ShippingMethodType.Economy,
                TotalShippingFee = fee,
                TotalPromotionAppliedShippingFee = afterItemReward ?? fee,
                Currency = "VND",
                IsSelected = true
            },
            // method không chọn: không bao giờ nhận giảm cấp đơn
            new ItemShippingMethodDto { Method = ShippingMethodType.Fastest, TotalShippingFee = fee * 2, TotalPromotionAppliedShippingFee = fee * 2, Currency = "VND" }
        ]);

    private static ItemShippingMethodDto Selected((int, List<ItemShippingMethodDto> Methods) item) => item.Methods.Single(x => x.IsSelected);

    [Fact]
    public void Policy_example_splits_an_order_freeship_by_original_fee()
    {
        var a = Item(1, 30_000m);
        var b = Item(2, 50_000m);

        var (fee, discount) = CheckoutPricing.CalculateSelectedShippingFee(
            [a, b], OrderLevel(ShipReward(PromotionRewardTypes.DiscountFixedPriceOnShipping, 20_000m)), "VND");

        Assert.Equal((80_000m, 20_000m), (fee, discount));
        Assert.Equal((7_500m, 22_500m), (Selected(a).OrderShippingDiscount, Selected(a).TotalPromotionAppliedShippingFee));
        Assert.Equal((12_500m, 37_500m), (Selected(b).OrderShippingDiscount, Selected(b).TotalPromotionAppliedShippingFee));
        Assert.Equal(0m, a.Item2[1].OrderShippingDiscount);
    }

    [Fact]
    public void Recalculation_is_idempotent_and_removing_the_promotion_restores_fees()
    {
        var a = Item(1, 30_000m);
        var b = Item(2, 50_000m);
        var promo = OrderLevel(ShipReward(PromotionRewardTypes.DiscountFixedPriceOnShipping, 20_000m));

        CheckoutPricing.CalculateSelectedShippingFee([a, b], promo, "VND");
        var (_, discount) = CheckoutPricing.CalculateSelectedShippingFee([a, b], promo, "VND");
        Assert.Equal(20_000m, discount);
        Assert.Equal(22_500m, Selected(a).TotalPromotionAppliedShippingFee);

        var (_, none) = CheckoutPricing.CalculateSelectedShippingFee([a, b], null, "VND");
        Assert.Equal(0m, none);
        Assert.Equal(30_000m, Selected(a).TotalPromotionAppliedShippingFee);
    }

    [Fact]
    public void Order_discount_applies_after_item_rewards_and_never_exceeds_an_item_fee()
    {
        // A đã được freeship cấp item (phí đủ điều kiện = 0): phần cấp đơn chỉ vào B
        var a = Item(1, 30_000m, afterItemReward: 0m);
        var b = Item(2, 50_000m);

        var (fee, discount) = CheckoutPricing.CalculateSelectedShippingFee(
            [a, b], OrderLevel(ShipReward(PromotionRewardTypes.DiscountFixedPriceOnShipping, 70_000m)), "VND");

        Assert.Equal(80_000m, fee);
        Assert.Equal(80_000m, discount); // 30k cấp item + 50k (tối đa phí còn lại) cấp đơn
        Assert.Equal(0m, Selected(a).OrderShippingDiscount);
        Assert.Equal((50_000m, 0m), (Selected(b).OrderShippingDiscount, Selected(b).TotalPromotionAppliedShippingFee));
    }

    [Theory]
    [InlineData(PromotionRewardTypes.FreeShipping, null, 15_000, 15_000)]           // freeship tối đa 15k
    [InlineData(PromotionRewardTypes.FreeShipping, null, null, 30_001)]              // freeship toàn bộ
    [InlineData(PromotionRewardTypes.DiscountPercentageOnShipping, 50, 10_000, 10_000)]
    [InlineData(PromotionRewardTypes.DiscountPercentageOnShipping, 50, null, 15_001)] // 15 000.5 → làm tròn
    public void Rounded_total_is_split_exactly(PromotionRewardTypes type, int? value, int? max, int expected)
    {
        var items = new[] { Item(1, 10_001m), Item(2, 10_000m), Item(3, 10_000m) };

        var (_, discount) = CheckoutPricing.CalculateSelectedShippingFee(
            items, OrderLevel(ShipReward(type, value, max)), "VND");

        Assert.Equal(expected, discount);
        Assert.Equal(expected, items.Sum(x => Selected(x).OrderShippingDiscount));
        Assert.All(items, x => Assert.True(Selected(x).TotalPromotionAppliedShippingFee >= 0));
    }

    [Fact]
    public void Item_level_percentage_shipping_reward_uses_the_configured_value_and_cap()
    {
        var methods = new List<ItemShippingMethodDto> { new() { Method = ShippingMethodType.Economy, TotalShippingFee = 40_000m, Currency = "VND" } };
        var evaluation = new PromotionEvaluationResultDto
        {
            Items = [new PromotionItemEvaluateResultDto
            {
                ProductVariantId = 1,
                Promotions = [new PromotionResultDto { Rewards = [ShipReward(PromotionRewardTypes.DiscountPercentageOnShipping, 50m, 15_000m)] }]
            }]
        };

        CheckoutPricing.ApplyShippingPromotions(1, methods, evaluation);

        // 50% của 40k = 20k, trần 15k (trước đây: DiscountAmount = 0 → không giảm)
        Assert.Equal(25_000m, methods[0].TotalPromotionAppliedShippingFee);
    }

    private static OrderItem Line(int variantId, decimal unitPrice, int qty) =>
        new() { ProductVariantID = variantId, UnitPrice = unitPrice, Quantity = qty };

    [Fact]
    public void Product_discount_snapshot_is_the_price_actually_paid()
    {
        var a = Line(1, 500_000m, 1);
        var b = Line(2, 100_000m, 3);
        var gift = new OrderItem { ProductVariantID = 9, UnitPrice = 0m, Quantity = 1, IsGift = true };

        var evaluation = new PromotionEvaluationResultDto
        {
            Items =
            [
                new PromotionItemEvaluateResultDto { ProductVariantId = 1, DiscountAmount = 100_000m },
                new PromotionItemEvaluateResultDto { ProductVariantId = 2, DiscountAmount = 0m }
            ],
            Order = new OrderPromotionEvaluateResultDto { DiscountAmount = 70_000m }
        };

        OrderItemPricing.ApplyProductDiscounts([a, b, gift], evaluation, 170_000m, "VND");

        // Cấp đơn 70k chia theo giá trị sau giảm cấp item: 400k : 300k
        Assert.Equal((140_000m, 40_000m), (a.ProductDiscountAmount, a.OrderProductDiscountAmount));
        Assert.Equal((30_000m, 30_000m), (b.ProductDiscountAmount, b.OrderProductDiscountAmount));
        Assert.Equal(360_000m, OrderItemPricing.PaidProductAmount(a));
        Assert.Equal(270_000m, OrderItemPricing.PaidProductAmount(b));
        Assert.Equal(0m, gift.ProductDiscountAmount);
    }

    [Fact]
    public void Rounded_order_discount_is_allocated_exactly_and_never_above_the_line_value()
    {
        var lines = new[] { Line(1, 10_001m, 1), Line(2, 10_001m, 1), Line(3, 10_001m, 1) };
        var evaluation = new PromotionEvaluationResultDto
        {
            Items = lines.Select(x => new PromotionItemEvaluateResultDto { ProductVariantId = x.ProductVariantID, DiscountAmount = 3_333.4m }).ToList(),
            Order = new OrderPromotionEvaluateResultDto { DiscountAmount = 1m }
        };

        // Giảm thô 10 001.2 → làm tròn 10 001 (CheckoutPricing.RoundDiscount)
        OrderItemPricing.ApplyProductDiscounts(lines, evaluation, 10_001m, "VND");
        Assert.Equal(10_001m, lines.Sum(x => x.ProductDiscountAmount));

        // Giảm vượt tiền hàng: bị cắt ở tiền hàng, không dòng nào âm
        OrderItemPricing.ApplyProductDiscounts(lines, evaluation, 50_000m, "VND");
        Assert.Equal(30_003m, lines.Sum(x => x.ProductDiscountAmount));
        Assert.All(lines, x => Assert.Equal(0m, OrderItemPricing.PaidProductAmount(x)));
    }

    [Fact]
    public void Partial_refunds_by_unit_add_up_to_the_paid_amount()
    {
        // 3 đơn vị, đã trả 100 000: hoàn lần lượt 1 + 1 + 1 đơn vị
        var first = OrderItemPricing.ShareForUnits(100_000m, 3, 0, 1, "VND");
        var second = OrderItemPricing.ShareForUnits(100_000m, 3, 1, 1, "VND");
        var third = OrderItemPricing.ShareForUnits(100_000m, 3, 2, 1, "VND");

        Assert.Equal((33_333m, 33_334m, 33_333m), (first, second, third));
        Assert.Equal(100_000m, first + second + third);

        // Hoàn 2 đơn vị một lần = hai lần 1 đơn vị
        Assert.Equal(first + second, OrderItemPricing.ShareForUnits(100_000m, 3, 0, 2, "VND"));
        Assert.Throws<BadRequestException>(() => OrderItemPricing.ShareForUnits(100_000m, 3, 2, 2, "VND"));
    }

    [Fact]
    public void Shipping_snapshot_records_the_paid_shipping_per_item()
    {
        var a = Item(1, 30_000m);
        var b = Item(2, 50_000m, afterItemReward: 45_000m);
        CheckoutPricing.CalculateSelectedShippingFee([a, b], OrderLevel(ShipReward(PromotionRewardTypes.DiscountFixedPriceOnShipping, 15_000m)), "VND");

        var lineA = Line(1, 1m, 1);
        var lineB = Line(2, 1m, 1);
        OrderItemPricing.ApplyShippingSnapshot([lineA, lineB], new Dictionary<int, ItemShippingMethodDto> { [1] = Selected(a), [2] = Selected(b) });

        // Phí đủ điều kiện 30k : 45k → 6k : 9k
        Assert.Equal((30_000m, 0m, 6_000m), (lineA.ShippingFeeAmount, lineA.ShippingDiscountAmount, lineA.OrderShippingDiscountAmount));
        Assert.Equal((50_000m, 5_000m, 9_000m), (lineB.ShippingFeeAmount, lineB.ShippingDiscountAmount, lineB.OrderShippingDiscountAmount));
        Assert.Equal(24_000m, OrderItemPricing.PaidShippingAmount(lineA));
        Assert.Equal(36_000m, OrderItemPricing.PaidShippingAmount(lineB));
    }
}
