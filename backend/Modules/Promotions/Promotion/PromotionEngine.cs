using System.Numerics;
using es;
using Microsoft.AspNetCore.Http.HttpResults;
using Newtonsoft.Json;
using Azure.Core.Serialization;
using System.Data;
using Microsoft.IdentityModel.Tokens;
using StackExchange.Redis;

public class PromotionEngine : IPromotionEngine
{
    private readonly IPromotionService _promotionService;
    private readonly IProductVariantRepository _productVariantRepository;
    private readonly IPromotionVoucherRepository _promotionVoucherRepository;
    private readonly IPromotionCouponRepository _promotionCouponRepository;
    private readonly IUserVoucherRepository _userVoucherRepository;
    private readonly PromotionChannelContext _channel;
    private readonly IGiftVariantCatalog _giftVariants;

    public PromotionEngine(
        IPromotionService promotionService,
        IProductVariantRepository productVariantRepository,
        IPromotionVoucherRepository promotionVoucherRepository,
        IPromotionCouponRepository promotionCouponRepository,
        IUserVoucherRepository userVoucherRepository,
        PromotionChannelContext channel,
        IGiftVariantCatalog giftVariants)
    {
        _giftVariants = giftVariants;
        _channel = channel;
        _userVoucherRepository = userVoucherRepository;
        _promotionService = promotionService;
        _productVariantRepository = productVariantRepository;
        _promotionVoucherRepository = promotionVoucherRepository;
        _promotionCouponRepository = promotionCouponRepository;
    }


    private bool Compare(
        decimal actualValue,
        PromotionOperator promotionOperator,
        decimal expectedValue)
    {
        return promotionOperator switch
        {
            PromotionOperator.Equal =>
                actualValue == expectedValue,

            PromotionOperator.NotEqual =>
                actualValue != expectedValue,

            PromotionOperator.GreaterThan =>
                actualValue > expectedValue,

            PromotionOperator.GreaterThanOrEqual =>
                actualValue >= expectedValue,

            PromotionOperator.LessThan =>
                actualValue < expectedValue,

            PromotionOperator.LessThanOrEqual =>
                actualValue <= expectedValue,

            _ => false
        };
    }
    //evaluations chứa các promotions đã thỏa
    //AlignedAutoPromotion sẽ nói với các promotions thỏa đó thì mỗi cái sẽ có tác động lên những item nào trong checkout
    private List<AlignedPromotion> GetAlignedPromotions(
     PromotionContext context,
     List<PromotionEvaluationResult> evaluations)
    {
        var result = new List<AlignedPromotion>();

        foreach (var evaluation in evaluations)
        {
            if (!evaluation.IsSatisfied)
                continue;

            var promotion = evaluation.Promotion;

            var matchedItems = promotion.Targets.Count > 0
                ? context.Items
                    .Where(item =>
                        promotion.Targets.Any(target =>
                            IsTargetMatched(target, item)))
                    .ToList()
                : [];

            result.Add(new AlignedPromotion
            {
                Evaluation = evaluation,
                Items = matchedItems
            });
        }

        return result;
    }

    private bool IsTargetMatched(
        PromotionTargetData target,
        PromotionContextItem item)
    {
        return target.TargetType switch
        {
            PromotionTargetType.Product =>
                target.TargetId == item.ProductId,

            PromotionTargetType.ProductVariant =>
                target.TargetId == item.ProductVariantId,

            PromotionTargetType.Category =>
                target.TargetId == item.CategoryId,

            PromotionTargetType.Tag =>
                item.TagIds.Contains(target.TargetId),

            _ => false
        };
    }
    //alignedPromotion có dạng: promotion 1 [a,b], promotion 2 [a,c]
    private List<AlignedPromotion> HandleConflictedPromotions(
    List<AlignedPromotion> promotions)
    {
        var result = new Dictionary<int, AlignedPromotion>();
        //Global promotion (promotion áp dụng toàn sàn)
        var globalPromotions = promotions.Where(x =>
        !HasOrderScopeRules(x) &&
        !HasItemScopeRules(x) &&
        !HasMatchedItemTargets(x)).ToList();

        // ============================================
        // 1. Phân loại promotion
        // ============================================

        // Chỉ có OrderScope:
        // - OrderSubTotal / UserRank
        // - Không có ItemScopeRules
        // - Không có ItemTargets
        //
        // Ví dụ:
        // Target = none
        // Rule   = OrderSubTotal >= 500k
        var orderOnlyPromotions = promotions
            .Where(promotion =>
                HasOrderScopeRules(promotion) &&
                !HasItemScopeRules(promotion) &&
                !HasMatchedItemTargets(promotion))
            .ToList();


        // Có ItemScopeRules hoặc có ItemTargets.
        //
        // Bao gồm:
        // 1. Target + ItemRule
        // 2. Target + OrderRule
        // 3. Target + NoRule
        // 4. NoTarget + ItemRule
        //
        // Ví dụ:
        // Target = Product A
        // Rule   = OrderSubTotal >= 500k
        //
        // Promotion vẫn thuộc itemPromotions vì
        // reward có thể được áp dụng vào Product A.
        var itemPromotions = promotions
            .Where(promotion =>
                HasItemScopeRules(promotion) ||
                HasMatchedItemTargets(promotion))
            .ToList();


        // ============================================
        // 2. Group item theo ProductVariantId
        // ============================================

        var itemGroups = itemPromotions
            .SelectMany(promotion => promotion.Items)
            .GroupBy(item => item.ProductVariantId);


        // ============================================
        // 3. Resolve stacking theo từng ProductVariant
        // ============================================

        foreach (var itemGroup in itemGroups)
        {
            var productVariantId = itemGroup.Key;

            var applicablePromotions = itemPromotions
                .Where(promotion =>
                    promotion.Items.Any(item =>
                        item.ProductVariantId == productVariantId))
                .ToList();

            var winners = ResolveStackingForItem(
                applicablePromotions);


            // ========================================
            // 4. Đưa item vào promotion thắng
            // ========================================

            foreach (var winner in winners)
            {
                var promotionId =
                    winner.Evaluation.Promotion.Id;

                if (!result.TryGetValue(
                        promotionId,
                        out var alignedPromotion))
                {
                    alignedPromotion = new AlignedPromotion
                    {
                        Evaluation = winner.Evaluation,
                        Items = []
                    };

                    result[promotionId] = alignedPromotion;
                }

                var item = winner.Items
                    .First(item =>
                        item.ProductVariantId == productVariantId);

                alignedPromotion.Items.Add(item);
            }
        }


        // ============================================
        // 5. Thêm promotion chỉ có Order Scope
        // ============================================

        // Promotion cấp order/toàn sàn cũng theo quy tắc Priority + không stack
        // mặc định (trước đây mọi promotion cấp order đều được cộng dồn)
        var orderLevelWinners = ResolveStackingForItem(
            orderOnlyPromotions
                .Concat(globalPromotions)
                .ToList());

        foreach (var promotion in orderLevelWinners)
        {
            var promotionId =
                promotion.Evaluation.Promotion.Id;

            result[promotionId] = promotion;
        }

        return result.Values.ToList();
    }

    private bool HasOrderScopeRules(
    AlignedPromotion promotion)
    {
        return promotion.Evaluation.RuleResults.Any(x =>
            x.Rule?.RuleType == PromotionRuleType.OrderSubTotal ||
            x.Rule?.RuleType == PromotionRuleType.UserRank);
    }

    private bool HasItemScopeRules(
        AlignedPromotion promotion)
    {
        return promotion.Evaluation.RuleResults.Any(x =>
            x.Rule?.RuleType == PromotionRuleType.Quantity ||
            x.Rule?.RuleType == PromotionRuleType.Amount);
    }

    private bool HasMatchedItemTargets(AlignedPromotion promotion)
    {
        return promotion.Evaluation.TargetResults.Any(x =>
           x.IsSatisFied);
    }

    private List<AlignedPromotion> ResolveStackingForItem(
      List<AlignedPromotion> promotions)
    {
        var sorted = promotions
            .OrderByDescending(x =>
                x.Evaluation.Promotion.Priority)
            .ThenByDescending(x =>
                GetTargetSpecificity(
                    x.Evaluation.Promotion))
            .ThenByDescending(x =>
                x.Evaluation.Promotion.Id)
            .ToList();

        if (sorted.Count == 0)
            return [];

        var highest = sorted[0];

        // Promotion cao nhất không cho stack
        // => chỉ promotion này được áp dụng
        if (!highest.Evaluation.Promotion.IsStackable)
            return [highest];

        // Promotion cao nhất cho stack
        // => chỉ lấy các promotion phía dưới cũng cho stack
        return sorted
            .Where(x =>
                x.Evaluation.Promotion.IsStackable)
            .ToList();
    }

    private int GetTargetSpecificity(PromotionData promotion)
    {
        if (promotion.Targets.Any(x =>
            x.TargetType == PromotionTargetType.ProductVariant))
            return 4;

        if (promotion.Targets.Any(x =>
            x.TargetType == PromotionTargetType.Product))
            return 3;

        if (promotion.Targets.Any(x =>
            x.TargetType == PromotionTargetType.Category))
            return 2;

        if (promotion.Targets.Any(x =>
            x.TargetType == PromotionTargetType.Tag))
            return 1;

        return 0;
    }
    private async Task<PromotionEvaluationResultDto>
      AppliedPromotionCheckoutData(
          List<AlignedPromotion> promotions,
          List<PromotionEvaluateItem> items)
    {
        var result = new PromotionEvaluationResultDto();

        // Quà cấp sản phẩm tính một lần cho cả khuyến mãi (số lượng × bội số, "cùng phiên bản" chia theo dòng mua);
        // trước đây quà cố định lặp lại cho MỌI dòng khớp đối tượng (mua 2 vị → 2 phần quà)
        var itemGifts = PlanItemGifts(promotions);

        /*
         * ============================================================
         * 1. BUILD ITEM PROMOTIONS
         * ============================================================
         *
         * Với từng item trong checkout:
         *
         *      Item
         *        ↓
         *      Promotions
         *        ↓
         *      Promotion nào có item này?
         *        ↓
         *      Build các reward
         *
         * Các promotion có Items sẽ được xử lý ở đây.
         */
        foreach (var item in items)
        {
            var originalAmount =
                item.UnitPrice * item.Quantity;

            var discountAmount = 0m;

            var appliedPromotions =
                new List<PromotionResultDto>();

            foreach (var promotion in promotions)
            {
                /*
                 * Promotion có áp dụng lên item này không?
                 *
                 * Nếu promotion có item context thì tìm
                 * item tương ứng trong promotion.
                 */
                var matchedContextItem =
                    promotion.Items.FirstOrDefault(x =>
                        x.ProductVariantId ==
                        item.ProductVariantId);

                if (matchedContextItem == null)
                    continue;

                var promotionDiscount = 0m;

                var rewardResults =
                    new List<PromotionRewardResultDto>();

                foreach (var reward in
                    promotion.Evaluation.Promotion.Rewards)
                {
                    var rewardResult =
                        reward.RewardType == PromotionRewardTypes.Gifting && reward.Gift != null
                            ? new PromotionRewardResultDto
                            {
                                PromotionRewardId = reward.Id,
                                RewardType = reward.RewardType,
                                Gift = itemGifts.GetValueOrDefault(
                                    (promotion.Evaluation.Promotion.Id, reward.Id, item.ProductVariantId))
                            }
                            : BuildRewardResult(
                                reward,
                                matchedContextItem,
                                item.Quantity);

                    /*
                     * Chỉ cộng monetary discount.
                     *
                     * Shipping reward:
                     *      DiscountAmount = 0
                     *
                     * Gift:
                     *      DiscountAmount = 0
                     *
                     * Vì vậy chúng không ảnh hưởng
                     * đến tổng tiền discount của item.
                     */
                    promotionDiscount +=
                        rewardResult.DiscountAmount;

                    /*
                     * Reward vẫn được giữ lại vì nó có thể là:
                     *
                     * - Gift
                     * - FreeShipping
                     * - Discount shipping
                     * - Discount tiền
                     */
                    if (IsMeaningfulReward(rewardResult))
                    {
                        rewardResults.Add(rewardResult);
                    }
                }

                /*
                 * Promotion không tạo ra bất kỳ reward thực tế nào
                 * thì bỏ qua.
                 */
                if (promotionDiscount <= 0 &&
                    rewardResults.Count == 0)
                {
                    continue;
                }

                /*
                 * Một promotion không thể giảm quá giá trị item.
                 */
                promotionDiscount =
                    Math.Min(
                        promotionDiscount,
                        originalAmount);

                discountAmount +=
                    promotionDiscount;

                appliedPromotions.Add(
                    new PromotionResultDto
                    {
                        PromotionId =
                            promotion.Evaluation.Promotion.Id,

                        PromotionName =
                            promotion.Evaluation.Promotion.Name,

                        DiscountAmount =
                            promotionDiscount,

                        Rewards =
                            rewardResults
                    });
            }

            /*
             * Tổng tất cả promotion trên item
             * không được vượt quá giá trị item.
             */
            discountAmount =
                Math.Min(
                    discountAmount,
                    originalAmount);

            result.Items.Add(
                new PromotionItemEvaluateResultDto
                {
                    ProductVariantId =
                        item.ProductVariantId,

                    Quantity =
                        item.Quantity,

                    OriginalAmount =
                        originalAmount,

                    DiscountAmount =
                        discountAmount,

                    FinalAmount =
                        originalAmount -
                        discountAmount,

                    Promotions =
                        appliedPromotions
                });
        }


        /*
         * ============================================================
         * 2. BUILD ORDER PROMOTIONS
         * ============================================================
         *
         * Các promotion không có Items sẽ được xử lý ở cấp Order.
         *
         * Bao gồm:
         *
         * - Order promotion
         * - Global promotion
         *
         * Hai loại này không cần tách riêng trong calculation.
         */
        var orderOriginalAmount =
            result.Items.Sum(x =>
                x.OriginalAmount);

        var orderDiscountAmount = 0m;

        var orderPromotions =
            new List<PromotionResultDto>();

        foreach (var promotion in promotions)
        {
            /*
             * Promotion đã có item context
             * thì đã được xử lý ở phần Item.
             */
            if (promotion.Items.Count > 0)
                continue;

            var promotionDiscount = 0m;

            var rewardResults =
                new List<PromotionRewardResultDto>();

            var orderMultiple = GiftRewardRules.Multiple(RuleFacts(promotion.Evaluation.RuleResults));

            foreach (var reward in
                promotion.Evaluation.Promotion.Rewards)
            {
                var rewardResult =
                    BuildOrderRewardResult(
                        reward,
                        orderOriginalAmount,
                        orderMultiple);

                /*
                 * Shipping reward không tạo discount tiền
                 * ở Promotion module.
                 */
                promotionDiscount +=
                    rewardResult.DiscountAmount;

                if (IsMeaningfulReward(rewardResult))
                {
                    rewardResults.Add(rewardResult);
                }
            }

            /*
             * Không có monetary discount
             * và cũng không có reward thực tế.
             */
            if (promotionDiscount <= 0 &&
                rewardResults.Count == 0)
            {
                continue;
            }

            /*
             * Một promotion cấp Order không được
             * giảm quá giá trị Order.
             */
            promotionDiscount =
                Math.Min(
                    promotionDiscount,
                    orderOriginalAmount);

            orderDiscountAmount +=
                promotionDiscount;

            orderPromotions.Add(
                new PromotionResultDto
                {
                    PromotionId =
                        promotion.Evaluation.Promotion.Id,

                    PromotionName =
                        promotion.Evaluation.Promotion.Name,

                    DiscountAmount =
                        promotionDiscount,

                    Rewards =
                        rewardResults
                });
        }

        /*
         * Tổng các Order promotion không được
         * vượt quá giá trị Order.
         */
        orderDiscountAmount =
            Math.Min(
                orderDiscountAmount,
                orderOriginalAmount);


        /*
         * ============================================================
         * 3. BUILD ORDER RESULT
         * ============================================================
         */
        result.Order =
            new OrderPromotionEvaluateResultDto
            {
                OriginalAmount =
                    orderOriginalAmount,

                DiscountAmount =
                    orderDiscountAmount,

                FinalAmount =
                    orderOriginalAmount -
                    orderDiscountAmount,

                Promotions =
                    orderPromotions
            };


        /*
         * ============================================================
         * 4. TOTAL DISCOUNT
         * ============================================================
         *
         * Chỉ tính monetary discount.
         *
         * Shipping discount chưa được tính ở đây vì
         * chưa có shipping rate.
         */
        result.TotalDiscountAmount =
            result.Items.Sum(x =>
                x.DiscountAmount)
            + result.Order.DiscountAmount;

        await ResolveGiftVariantsAsync(result, items);

        return result;
    }

    // Quà cấp sản phẩm theo (khuyến mãi, reward, dòng mua) — GiftRewardRules: số lượng × bội số (nếu bật lặp),
    // "cùng phiên bản khách mua" chia cho các dòng khớp theo số lượng; kiểu khác gắn vào dòng khớp đầu tiên.
    private static Dictionary<(int PromotionId, int RewardId, int VariantId), RewardResultDto> PlanItemGifts(
        List<AlignedPromotion> promotions)
    {
        var plan = new Dictionary<(int PromotionId, int RewardId, int VariantId), RewardResultDto>();
        foreach (var promotion in promotions.Where(x => x.Items.Count > 0))
        {
            var lines = promotion.Items
                .GroupBy(x => x.ProductVariantId)
                .Select(x => (VariantId: x.Key, ProductId: x.First().ProductId, Quantity: x.Sum(i => i.Quantity)))
                .ToList();
            var multiple = promotion.Evaluation.TargetResults
                .Where(x => x.IsSatisFied)
                .Select(x => GiftRewardRules.Multiple(RuleFacts(x.RuleResults)))
                .DefaultIfEmpty(GiftRewardRules.Multiple(RuleFacts(promotion.Evaluation.RuleResults)))
                .Max();
            var promotionId = promotion.Evaluation.Promotion.Id;

            foreach (var reward in promotion.Evaluation.Promotion.Rewards
                         .Where(x => x.RewardType == PromotionRewardTypes.Gifting && x.Gift != null))
            {
                var gift = reward.Gift!;
                var total = GiftRewardRules.TotalQuantity(gift, multiple);
                if (total <= 0)
                    continue;

                if (gift.Mode == GiftMode.SamePurchasedVariant)
                {
                    foreach (var (variantId, quantity) in GiftRewardRules.Distribute(
                                 total, lines.Select(x => (x.VariantId, x.Quantity)).ToList()))
                        plan[(promotionId, reward.Id, variantId)] = new RewardResultDto
                        {
                            ProductId = lines.First(x => x.VariantId == variantId).ProductId,
                            ProductVariantId = variantId,
                            Quantity = quantity,
                            AllowSubstitute = true
                        };
                    continue;
                }

                plan[(promotionId, reward.Id, lines[0].VariantId)] = new RewardResultDto
                {
                    ProductId = gift.ProductId,
                    ProductVariantId = gift.ProductVariantId,
                    Quantity = total,
                    AllowSubstitute = gift.Mode == GiftMode.AnyVariantOfProduct
                };
            }
        }
        return plan;
    }

    private static IEnumerable<(PromotionRuleType Type, PromotionOperator Operator, decimal Threshold, decimal? Actual)> RuleFacts(
        IEnumerable<PromotionRuleEvaluationResult>? results) =>
        (results ?? [])
            .Where(x => x.Rule != null && x.IsSatisfied)
            .Select(x => (
                x.Rule!.RuleType,
                x.Rule.Operator,
                decimal.TryParse(x.Rule.Value, System.Globalization.NumberStyles.Number,
                    System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : 0m,
                x.ActualValue));

    // Chọn phiên bản quà thật theo tồn bán được (GiftRewardRules.ChooseVariant) + điền tên / ảnh. Tồn dành cho quà = tồn bán được
    // trừ hàng khách đang mua cùng phiên bản và quà đã chọn trước (quà là hàng bán: mua 10 tặng 2 cần 12 cái). Không chọn được:
    // giữ phiên bản ưu tiên (checkout báo "quà đã hết hàng", đặt đơn bỏ quà); không bao giờ tặng phiên bản ngoài sản phẩm.
    private async Task ResolveGiftVariantsAsync(PromotionEvaluationResultDto result, List<PromotionEvaluateItem> items)
    {
        var gifts = result.Items.SelectMany(x => x.Promotions)
            .Concat(result.Order?.Promotions ?? [])
            .SelectMany(x => x.Rewards)
            .Select(x => x.Gift)
            .OfType<RewardResultDto>()
            .Where(x => x.Quantity > 0)
            .ToList();
        if (gifts.Count == 0)
            return;

        var options = await _giftVariants.ForAsync(
            gifts.Where(x => x.AllowSubstitute).Select(x => x.ProductId).ToList(),
            gifts.Where(x => x.ProductVariantId > 0).Select(x => x.ProductVariantId).ToList());
        var byVariant = options.ToDictionary(x => x.ProductVariantId);
        var left = options.ToDictionary(
            x => x.ProductVariantId,
            x => x.Free - items.Where(i => i.ProductVariantId == x.ProductVariantId).Sum(i => i.Quantity));

        foreach (var gift in gifts)
        {
            var candidates = options
                .Where(x => gift.AllowSubstitute ? x.ProductId == gift.ProductId : x.ProductVariantId == gift.ProductVariantId)
                .ToDictionary(x => x.ProductVariantId, x => left.GetValueOrDefault(x.ProductVariantId));
            var chosen = GiftRewardRules.ChooseVariant(
                gift.ProductVariantId > 0 ? gift.ProductVariantId : null, gift.AllowSubstitute, candidates, gift.Quantity);

            if (chosen is int variantId)
            {
                gift.ProductVariantId = variantId;
                left[variantId] -= gift.Quantity;
            }
            else if (gift.ProductVariantId <= 0)
            {
                gift.ProductVariantId = candidates.Keys.OrderBy(x => x).FirstOrDefault();
            }

            if (byVariant.TryGetValue(gift.ProductVariantId, out var option))
            {
                gift.ProductId = option.ProductId;
                gift.ProductName = option.ProductName;
                gift.VariantLabel = option.VariantLabel;
                gift.PrimaryImageUrl = option.ImageUrl;
            }
        }
    }

    private PromotionRewardResultDto BuildOrderRewardResult(
        PromotionRewardData reward,
        decimal orderOriginalAmount,
        int multiple)
    {
        var result = new PromotionRewardResultDto
        {
            PromotionRewardId = reward.Id,
            RewardType = reward.RewardType
        };

        result.DiscountAmount =
            CalculateOrderReward(
                reward,
                orderOriginalAmount);
        //lấy promotion shipping
        if (
     reward.RewardType == PromotionRewardTypes.FreeShipping ||
     reward.RewardType == PromotionRewardTypes.DiscountPercentageOnShipping ||
     reward.RewardType == PromotionRewardTypes.DiscountFixedPriceOnShipping
 )
        {
            result.ShippingPromotion = reward.ShippingPromotion;
        }

        if (reward.RewardType ==
            PromotionRewardTypes.Gifting &&
            reward.Gift != null)
        {
            // Quà cấp đơn: "cùng phiên bản khách mua" không có dòng nguồn → không tặng
            if (reward.Gift.Mode != GiftMode.SamePurchasedVariant)
                result.Gift = new RewardResultDto
                {
                    ProductId = reward.Gift.ProductId,
                    ProductVariantId = reward.Gift.ProductVariantId,
                    Quantity = GiftRewardRules.TotalQuantity(reward.Gift, multiple),
                    AllowSubstitute = reward.Gift.Mode == GiftMode.AnyVariantOfProduct
                };
        }

        return result;
    }
    private decimal CalculateOrderReward(
        PromotionRewardData reward,
        decimal orderOriginalAmount)
    {
        return reward.RewardType switch
        {
            PromotionRewardTypes.DiscountPercentage =>
            ApplyMaxDiscount(orderOriginalAmount *
                reward.Value /
                100m, reward.MaxDiscountValue),


            PromotionRewardTypes.DiscountFixedPrice =>
                Math.Min(
                    orderOriginalAmount,
                    reward.Value),

            _ => 0m
        };
    }
    private bool IsMeaningfulReward(
    PromotionRewardResultDto reward)
    {
        return
            reward.DiscountAmount > 0 ||
            reward.Gift != null ||
            reward.ShippingPromotion != null;
    }
    private PromotionRewardResultDto BuildRewardResult(
        PromotionRewardData reward,
        PromotionContextItem? item,
        int quantity)
    {
        var result = new PromotionRewardResultDto
        {
            PromotionRewardId = reward.Id,
            RewardType = reward.RewardType
        };

        if (reward.RewardType ==
            PromotionRewardTypes.Gifting &&
            reward.Gift != null)
        {
            result.Gift = new RewardResultDto
            {
                ProductId = reward.Gift.ProductId,
                ProductVariantId = reward.Gift.ProductVariantId,
                Quantity = reward.Gift.Quantity
            };

            return result;
        }
        //kiểm tra reward freeship, discountOnShipping
        if (
        reward.RewardType == PromotionRewardTypes.FreeShipping ||
        reward.RewardType == PromotionRewardTypes.DiscountPercentageOnShipping ||
        reward.RewardType == PromotionRewardTypes.DiscountFixedPriceOnShipping
    )
        {
            result.ShippingPromotion = reward.ShippingPromotion;
            return result;
        }


        if (item != null)
        {
            result.DiscountAmount =
                CalculateReward(
                    reward,
                    item,
                    quantity);
        }

        return result;
    }
    // m là hậu tố đại diện cho kiểu decimal giống 100f là float
    //tính discountValue 
    private decimal CalculateReward(
     PromotionRewardData reward,
     PromotionContextItem item,
     int quantity)
    {
        var value = reward.Value;

        return (reward.RewardType, reward.RewardApplicationScope) switch
        {
            (
                PromotionRewardTypes.DiscountPercentage,
                RewardApplicationScope.PerUnit
            ) =>
                ApplyMaxDiscount(
                    (item.UnitPrice * value / 100m) * quantity,
                    reward.MaxDiscountValue
                ),

            (
                PromotionRewardTypes.DiscountFixedPrice,
                RewardApplicationScope.PerUnit
            ) =>
                ApplyMaxDiscount(
                    value * quantity,
                    reward.MaxDiscountValue
                ),
            (
               PromotionRewardTypes.DiscountFixedPrice,
               RewardApplicationScope.Total
           ) => Math.Min(
        value,
        item.UnitPrice * quantity),

            (
               PromotionRewardTypes.DiscountPercentage,
               RewardApplicationScope.Total
           ) => ApplyMaxDiscount((item.UnitPrice * quantity) * value / 100m, reward.MaxDiscountValue),

            _ => 0m
        };
    }

    private decimal ApplyMaxDiscount(
        decimal discount,
        decimal? maxDiscount)
    {
        return maxDiscount.HasValue
            ? Math.Min(discount, maxDiscount.Value)
            : discount;
    }


    // ============================================================
    // MAIN EVALUATION
    // ============================================================


    //chỉ evaluatePromotion auto, ko apply change
    private async Task<List<AlignedPromotion>>
        EvaluateAutoPromotionsAsync(
            PromotionContext promotionContext,
            List<PromotionEvaluateItem> promotionEvaluateItems)
    {
        // ============================================================
        // 1. PREPARE TARGET ITEMS
        // ============================================================

        var targetItems =
            await _promotionService.PrepareTargetItems(
                promotionEvaluateItems);


        // ============================================================
        // 2. GET AUTO PROMOTION CANDIDATES
        // ============================================================

        var promotionCandidates =
            await _promotionService.GetPromotionCandidates(
                targetItems);


        // ============================================================
        // 3. EVALUATE AUTO PROMOTIONS
        // ============================================================

        var evaluations =
            promotionCandidates
                .Select(candidate =>
                    EvaluatePromotion(
                        promotionContext,
                        candidate))
                .Where(result => result.IsSatisfied)
                .ToList();


        // ============================================================
        // 4. ALIGN PROMOTIONS TO ITEMS
        // ============================================================

        var alignedPromotions =
            AlignPromotionsToItems(
                promotionContext,
                evaluations);


        // ============================================================
        // 5. RESOLVE AUTO PROMOTION CONFLICTS
        // ============================================================

        var finalAutoPromotions =
            HandleConflictedPromotions(
                alignedPromotions);


        return finalAutoPromotions;
    }

    // ============================================================
    // LOAD USER APPLIED PROMOTIONS
    // ============================================================

    private async Task<List<Promotion>>
        GetUserAppliedPromotionsAsync(
            List<PromotionImplementation> implementations,
            int userId)
    {
        var promotions = new List<Promotion>();
        var now = DateTime.UtcNow;


        // ------------------------------------------------------------
        // Voucher IDs
        // ------------------------------------------------------------

        var voucherIds = implementations
            .Where(x => x.VoucherId.HasValue)
            .Select(x => x.VoucherId!.Value)
            .Distinct()
            .ToList();


        // ------------------------------------------------------------
        // Coupon IDs
        // ------------------------------------------------------------

        var couponIds = implementations
            .Where(x => x.CouponId.HasValue)
            .Select(x => x.CouponId!.Value)
            .Distinct()
            .ToList();


        // ------------------------------------------------------------
        // Load Voucher Promotions
        // ------------------------------------------------------------

        if (voucherIds.Count > 0)
        {
            var promotionVouchers =
                await _promotionVoucherRepository
                    .GetByVoucherIdsAsync(voucherIds);

            // Chỉ voucher user sở hữu, chưa dùng, còn hiệu lực và còn lượt
            foreach (var voucher in promotionVouchers)
            {
                if (await GetVoucherInvalidReasonAsync(voucher, userId, now) == null)
                {
                    promotions.Add(voucher.Promotion);
                }
            }
        }


        // ------------------------------------------------------------
        // Load Coupon Promotions
        // ------------------------------------------------------------

        if (couponIds.Count > 0)
        {
            var promotionCoupons =
                await _promotionCouponRepository
                    .GetByCouponIdsAsync(couponIds);

            // Chỉ coupon còn hiệu lực, còn lượt và user chưa từng dùng
            foreach (var coupon in promotionCoupons)
            {
                if (await GetCouponInvalidReasonAsync(coupon, userId, now) == null)
                {
                    promotions.Add(coupon.Promotion);
                }
            }
        }


        // ------------------------------------------------------------
        // Remove duplicate promotion
        // ------------------------------------------------------------

        return promotions
            .GroupBy(x => x.Id)
            .Select(x => x.First())
            .ToList();
    }
    //lấy autopromotion làm nền, apply thêm userAppliedPromotion, ko tính apply result
    private async Task<UserAppliedPromotionResolutionResult>
     EvaluateUserAppliedPromotionsAsync(
         PromotionContext promotionContext,
         List<PromotionTargetItem> targetItems,
         List<AlignedPromotion> autoPromotions,
         List<PromotionImplementation> existingImplementations,
         int userId)
    {
        var userAppliedPromotions =
            await GetUserAppliedPromotionsAsync(
                existingImplementations,
                userId);

        var userAppliedCandidates =
            _promotionService.GetUserAppliedPromotionCandidates(
                userAppliedPromotions,
                targetItems);

        var userAppliedEvaluations =
            userAppliedCandidates
                .Select(candidate =>
                    EvaluatePromotion(
                        promotionContext,
                        candidate))
                .Where(result => result.IsSatisfied)
                .ToList();

        var alignedUserAppliedPromotions =
            AlignPromotionsToItems(
                promotionContext,
                userAppliedEvaluations);

        var userAppliedResolution =
            ResolveUserAppliedPromotionConflicts(
                alignedUserAppliedPromotions);

        var finalPromotions =
            autoPromotions
                .Concat(userAppliedResolution.ActiveUserPromotions)
                .ToList();

        return new UserAppliedPromotionResolutionResult
        {
            FinalPromotions = finalPromotions,

            RemovedPromotions =
                userAppliedResolution.RemovedPromotions,

            ActiveUserPromotions =
                userAppliedResolution.ActiveUserPromotions
        };
    }

    //evaluate autopromotion + apply result
    public async Task<PromotionEvaluationResultDto>
        EvaluateAsync(
            List<OrderItemDto> items,
            int userId)
    {
        // ============================================================
        // 1. BUILD PROMOTION CONTEXT
        // ============================================================

        var productVariantIds =
            items
                .Select(x => x.ProductVariantId)
                .Distinct()
                .ToList();

        var productVariants =
            await _productVariantRepository
                .GetAllProductVariantByIdsAsync(
                    productVariantIds);

        var promotionEvaluateItems =
            productVariants
                .Select(productVariant =>
                {
                    var checkoutItem =
                        items.First(
                            x => x.ProductVariantId ==
                                 productVariant.Id);

                    return new PromotionEvaluateItem
                    {
                        ProductVariantId =
                            productVariant.Id,

                        ProductId =
                            productVariant.ProductID,

                        CategoryId =
                            productVariant.Product.CategoryID,

                        TagIds =
                            productVariant.Product.ProductTags
                                .Select(x => x.TagId)
                                .ToList(),

                        UnitPrice =
                            productVariant.Price,

                        Quantity =
                            checkoutItem.Quantity
                    };
                })
                .ToList();

        var promotionContext =
            await _promotionService.PreparePromotionContext(
                promotionEvaluateItems,
                userId);


        // ============================================================
        // 2. EVALUATE AUTO PROMOTIONS
        // ============================================================

        var autoPromotions =
            await EvaluateAutoPromotionsAsync(
                promotionContext,
                promotionEvaluateItems);


        // ============================================================
        // 3. APPLY PROMOTION REWARDS
        // ============================================================

        return await AppliedPromotionCheckoutData(
            autoPromotions,
            promotionEvaluateItems);
    }

    //hàm tổng: tính lại autoPromotion,userAppliedPromotion + apply result
    public async Task<UserAppliedPromotionEvaluationResult>
    EvaluateUserAppliedPromotionAsync(
        List<OrderItemDto> items,
        List<PromotionImplementation> existingImplementations,
        PromotionImplementation newImplementation,
        int userId)
{
    // Voucher/coupon user vừa áp dụng phải hợp lệ với user này
    await EnsureUserImplementationValidAsync(newImplementation, userId);

    // ============================================================
    // 1. BUILD PROMOTION CONTEXT
    // ============================================================

    var promotionEvaluateItems =
        await BuildPromotionEvaluateItemsAsync(items);

    var promotionContext =
        await _promotionService.PreparePromotionContext(
            promotionEvaluateItems,
            userId);

    var targetItems =
        await _promotionService.PrepareTargetItems(
            promotionEvaluateItems);


    // ============================================================
    // 2. EVALUATE AUTO PROMOTIONS
    // ============================================================

    var autoPromotions =
        await EvaluateAutoPromotionsAsync(
            promotionContext,
            promotionEvaluateItems);


    // ============================================================
    // 3. EVALUATE USER APPLIED PROMOTIONS
    // ============================================================

    var userAppliedResult =
        await EvaluateUserAppliedPromotionsAsync(
            promotionContext,
            targetItems,
            autoPromotions,
            existingImplementations,
                userId);


    // ============================================================
    // 4. APPLY FINAL PROMOTION REWARDS
    // ============================================================

    var evaluationResult =
        await AppliedPromotionCheckoutData(
            userAppliedResult.FinalPromotions,
            promotionEvaluateItems);


    // ============================================================
    // 5. RETURN
    // ============================================================

    return new UserAppliedPromotionEvaluationResult
    {
        Evaluation =
            evaluationResult,

        // Giữ lại Auto Promotions để lưu Redis
        // và reuse khi Apply Voucher/Coupon.
        AutoPromotions =
            autoPromotions,

        RemovedPromotions =
            userAppliedResult.RemovedPromotions,

        ActiveUserPromotions =
            userAppliedResult.ActiveUserPromotions
    };
}
    

    //tính auto + userAppliedPromotion cho case quantity/item cart thay đổi
    // Cart thay đổi
    public async Task<UserAppliedPromotionEvaluationResult>
        RecalculatePromotionsAsync(
            List<OrderItemDto> items,
            List<PromotionImplementation> existingImplementations,
            int userId)
    {
        var promotionEvaluateItems =
            await BuildPromotionEvaluateItemsAsync(items);

        var promotionContext =
            await _promotionService.PreparePromotionContext(
                promotionEvaluateItems,
                userId);

        var targetItems =
            await _promotionService.PrepareTargetItems(
                promotionEvaluateItems);

        // Auto phải evaluate lại
        var autoPromotions =
            await EvaluateAutoPromotionsAsync(
                promotionContext,
                promotionEvaluateItems);

        // Existing User Applied cũng phải evaluate lại
        var userAppliedResult =
            await EvaluateUserAppliedPromotionsAsync(
                promotionContext,
                targetItems,
                autoPromotions,
                existingImplementations,
                userId);

        var evaluationResult =
            await AppliedPromotionCheckoutData(
                userAppliedResult.FinalPromotions,
                promotionEvaluateItems);

        return new UserAppliedPromotionEvaluationResult
        {
            Evaluation = evaluationResult,
            RemovedPromotions =
                userAppliedResult.RemovedPromotions,
            AutoPromotions =autoPromotions,
            ActiveUserPromotions =
                userAppliedResult.ActiveUserPromotions
        };
    }

    //tính userAppliedPromotion trên nền autoPromotion có trả về result đã applied vô
    public async Task<UserAppliedPromotionEvaluationResult>
        ApplyUserPromotionAsync(
            List<OrderItemDto> items,
            List<AlignedPromotion> autoPromotions,
            List<PromotionImplementation> existingImplementations,
            PromotionImplementation? newImplementation,
            int userId)
    {
        // Voucher/coupon user vừa áp dụng phải hợp lệ với user này. null = không có mã mới
        // (checkout giỏ không áp mã): trước đây NullReferenceException → checkout 500
        var newPromotionId = newImplementation != null
            ? await EnsureUserImplementationValidAsync(newImplementation, userId)
            : null;

        // Build context

        var promotionEvaluateItems =
    await BuildPromotionEvaluateItemsAsync(items);


        var promotionContext =
            await _promotionService.PreparePromotionContext(
                promotionEvaluateItems,
                userId);

        var targetItems =
            await _promotionService.PrepareTargetItems(
                promotionEvaluateItems);

        var allImplementations =
            newImplementation == null
                ? existingImplementations.ToList()
                : existingImplementations
                    .Append(newImplementation)
                    .ToList();

        // Chỉ xử lý UserApplied
        var userAppliedResult =
            await EvaluateUserAppliedPromotionsAsync(
                promotionContext,
                targetItems,
                autoPromotions,
                allImplementations,
                userId);

        // Tính lại reward trên tập promotion cuối cùng
        var evaluationResult =
            await AppliedPromotionCheckoutData(
                userAppliedResult.FinalPromotions,
                promotionEvaluateItems);

        return new UserAppliedPromotionEvaluationResult
        {
            Evaluation = evaluationResult,
            AutoPromotions = autoPromotions,
            RemovedPromotions = userAppliedResult.RemovedPromotions,
            ActiveUserPromotions = userAppliedResult.ActiveUserPromotions,
            NewImplementationNotAppliedReason = PromotionApplyRules.NotAppliedReason(
                newPromotionId,
                userAppliedResult.ActiveUserPromotions.Select(x => x.Evaluation.Promotion.Id),
                userAppliedResult.RemovedPromotions)
        };
    }

    // ============================================================
    // ALIGN PROMOTIONS TO ITEMS
    // ============================================================

    private List<AlignedPromotion>
        AlignPromotionsToItems(
            PromotionContext context,
            List<PromotionEvaluationResult> evaluations)
    {
        var result = new List<AlignedPromotion>();

        foreach (var evaluation in evaluations)
        {
            if (!evaluation.IsSatisfied)
                continue;

            var promotion =
                evaluation.Promotion;

            var matchedItems =
                promotion.Targets.Count > 0
                    ? context.Items
                        .Where(item =>
                            promotion.Targets.Any(target =>
                                IsTargetMatched(
                                    target,
                                    item)))
                        .ToList()
                    : [];

            result.Add(
                new AlignedPromotion
                {
                    Evaluation = evaluation,

                    Items = matchedItems
                });
        }

        return result;
    }


    // ============================================================
    // RESOLVE USER APPLIED PROMOTIONS
    // ============================================================

    private UserAppliedPromotionResolutionResult
        ResolveUserAppliedPromotionConflicts(
            List<AlignedPromotion> userAppliedPromotions)
    {
        var activePromotions =
            new List<AlignedPromotion>();

        var removedPromotions =
            new List<PromotionConflictResult>();

        foreach (var promotion in userAppliedPromotions
            .OrderByDescending(
                x => x.Evaluation.Promotion.Priority))
        {
            var conflictingPromotion =
                activePromotions.FirstOrDefault(
                    active =>
                        HasPromotionConflict(
                            active,
                            promotion));

            // Không conflict → giữ promotion
            if (conflictingPromotion == null)
            {
                activePromotions.Add(promotion);
                continue;
            }

            // Vì đã sort Priority giảm dần,
            // conflictingPromotion luôn có Priority >= promotion.
            removedPromotions.Add(
                CreatePromotionConflictResult(
                    promotion,
                    "Conflicted with an existing higher-priority promotion."));
        }

        return new UserAppliedPromotionResolutionResult
        {
            ActiveUserPromotions =
                activePromotions,

            RemovedPromotions =
                removedPromotions,

            FinalPromotions =
                activePromotions
        };
    }

    private PromotionConflictResult CreatePromotionConflictResult(
        AlignedPromotion removedPromotion,
        string reason)
    {
        return new PromotionConflictResult
        {
            PromotionId =
                removedPromotion.Evaluation.PromotionId,

            PromotionName =
                removedPromotion.Evaluation.Promotion.Name,

            Reason = reason
        };
    }

    private bool HasPromotionConflict(
        AlignedPromotion first,
        AlignedPromotion second)
    {
        // Nếu cả hai promotion đều cho phép stack
        // thì không conflict.
        if (first.Evaluation.Promotion.IsStackable &&
            second.Evaluation.Promotion.IsStackable)
        {
            return false;
        }

        // Không có item nào bị tác động chung
        // thì không conflict.
        var hasCommonItem =
            first.Items.Any(firstItem =>
                second.Items.Any(secondItem =>
                    firstItem.ProductVariantId ==
                    secondItem.ProductVariantId));

        return hasCommonItem;
    }

    // ============================================================
    // CHECK PROMOTION CONFLICT
    // ============================================================

    private bool ArePromotionsConflicting(
        AlignedPromotion existingPromotion,
        AlignedPromotion newPromotion)
    {
        var existing =
            existingPromotion.Evaluation.Promotion;

        var @new =
            newPromotion.Evaluation.Promotion;


        // ------------------------------------------------------------
        // If both are stackable -> no conflict
        // ------------------------------------------------------------

        if (existing.IsStackable &&
            @new.IsStackable)
        {
            return false;
        }


        // ------------------------------------------------------------
        // If either promotion is non-stackable,
        // check whether they affect the same scope.
        // ------------------------------------------------------------

        var existingItems =
            existingPromotion.Items
                .Select(x => x.ProductVariantId)
                .ToHashSet();

        var newItems =
            newPromotion.Items
                .Select(x => x.ProductVariantId)
                .ToHashSet();


        // ------------------------------------------------------------
        // Order-level promotion
        // ------------------------------------------------------------

        if (existingItems.Count == 0 ||
            newItems.Count == 0)
        {
            return true;
        }


        // ------------------------------------------------------------
        // Item-level promotion
        // ------------------------------------------------------------

        return existingItems
            .Overlaps(newItems);
    }


    // ============================================================
    // CALCULATE FINAL PROMOTION RESULT
    // ============================================================

    private async Task<PromotionEvaluationResultDto>
        CalculatePromotionResult(
            List<AlignedPromotion> promotions,
            List<PromotionEvaluateItem> items)
    {
        return await AppliedPromotionCheckoutData(
            promotions,
            items);
    }


    // ============================================================
    // GET PROMOTION ID FROM IMPLEMENTATION
    // ============================================================

    private int GetPromotionIdFromImplementation(
        PromotionImplementation implementation)
    {
        if (implementation.VoucherId.HasValue)
        {
            // This assumes PromotionImplementation has already
            // resolved PromotionId.
            //
            // If it doesn't, this method should be changed to
            // use the loaded Promotion entity instead.
        }

        throw new InvalidOperationException(
            "PromotionImplementation must provide PromotionId " +
            "or the promotion must be resolved before conflict handling.");
    }


    // ============================================================
    // RESOLUTION RESULT
    // ============================================================

    private class PromotionResolutionResult
    {
        public List<AlignedPromotion> FinalPromotions { get; set; } = [];

        public List<PromotionConflictResult> Conflicts { get; set; } = [];
    }


    private bool EvaluateLogicalOperator(
        RuleLogicalOperator? logicalOperator,
        IEnumerable<bool> results)
    {
        var operatorValue =
            logicalOperator ?? RuleLogicalOperator.And;

        return operatorValue switch
        {
            RuleLogicalOperator.And =>
                results.All(x => x),

            RuleLogicalOperator.Or =>
                results.Any(x => x),

            _ => false
        };
    }

    private PromotionEvaluationResult EvaluatePromotion(
      PromotionContext context,
      PromotionCandidate candidate)
    {
        var promotion = candidate.Promotion;

        // ==========================================
        // 1. Promotion không có target
        // ==========================================
        if (candidate.MatchedTargets.Count == 0)
        {
            // Không có rule
            // => mặc định promotion thỏa mãn
            if (promotion.Rules.Count == 0)
            {
                return new PromotionEvaluationResult
                {
                    Promotion = promotion,
                    // s15s: trước không gán → mọi kết quả xung đột báo PromotionId 0
                    PromotionId = promotion.Id,
                    IsSatisfied = true,
                    RuleResults = [],
                    TargetResults = []
                };
            }

            var ruleResults = promotion.Rules
                .Select(rule =>
                    EvaluateRule(
                        rule,
                        context,
                        null))
                .ToList();

            var isSatisfied =
                EvaluateLogicalOperator(
                    promotion.RuleLogicalOperator,
                    ruleResults.Select(x => x.IsSatisfied));

            return new PromotionEvaluationResult
            {
                Promotion = promotion,
                // s15s: trước không gán → mọi kết quả xung đột báo PromotionId 0
                PromotionId = promotion.Id,
                IsSatisfied = isSatisfied,
                RuleResults = ruleResults,
                TargetResults = []
            };
        }

        // ==========================================
        // 2. Promotion có target
        // ==========================================
        var targetResults = candidate.MatchedTargets
            .Select(target =>
                EvaluateTarget(
                    context,
                    promotion,
                    target))
            .ToList();

        var isPromotionSatisfied =
            targetResults.Any(x => x.IsSatisFied);

        return new PromotionEvaluationResult
        {
            Promotion = promotion,
            // s15s: trước không gán → mọi kết quả xung đột báo PromotionId 0
            PromotionId = promotion.Id,
            IsSatisfied = isPromotionSatisfied,
            TargetResults = targetResults,
            RuleResults = []
        };
    }

    private PromotionTargetEvaluationResult EvaluateTarget(
     PromotionContext context,
     PromotionData promotion,
     PromotionTargetData target)
    {
        if (promotion.Rules.Count == 0)
        {
            return new PromotionTargetEvaluationResult
            {
                Target = target,
                IsSatisFied = true,
                RuleResults = []
            };
        }

        var ruleResults = promotion.Rules
            .Select(rule =>
                EvaluateRule(
                    rule,
                    context,
                    target))
            .ToList();

        var isSatisfied =
            EvaluateLogicalOperator(
                promotion.RuleLogicalOperator,
                ruleResults.Select(x => x.IsSatisfied));

        return new PromotionTargetEvaluationResult
        {
            Target = target,
            IsSatisFied = isSatisfied,
            RuleResults = ruleResults
        };
    }


    private PromotionRuleEvaluationResult EvaluateRule(
    PromotionRuleData rule,
    PromotionContext context,
    PromotionTargetData? target)
    {
        var actualValue =
            InterpretRule(
                context,
                rule,
                target);

        if (!actualValue.HasValue)
        {
            return new PromotionRuleEvaluationResult
            {
                Rule = rule,
                ActualValue = null,
                IsSatisfied = false
            };
        }

        // Giá trị rule lưu dạng chuỗi -> parse theo InvariantCulture (không phụ thuộc culture server)
        if (!decimal.TryParse(
                rule.Value,
                System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture,
                out var expectedValue))
        {
            throw new BadRequestException(
                $"Giá trị '{rule.Value}' của PromotionRule không hợp lệ.");
        }

        // UserRank: giá trị điều kiện là Id hạng → đổi sang điểm của hạng đó (trước s15 so thẳng Id: "≥ Vàng" sai
        // khi hạng được tạo không theo thứ tự). Hạng đã bị xóa → điều kiện không thỏa.
        if (rule.RuleType == PromotionRuleType.UserRank)
        {
            if (!context.RankPointsById.TryGetValue((int)expectedValue, out var rankPoints))
            {
                return new PromotionRuleEvaluationResult { Rule = rule, ActualValue = actualValue, IsSatisfied = false };
            }
            expectedValue = rankPoints;
        }

        var isSatisfied = Compare(
            actualValue.Value,
            rule.Operator,
            expectedValue);

        return new PromotionRuleEvaluationResult
        {
            Rule = rule,
            ActualValue = actualValue,
            IsSatisfied = isSatisfied
        };
    }

    private decimal GetTargetQuantity(
      PromotionContext context,
      PromotionTargetData target)
    {
        return target.TargetType switch
        {
            PromotionTargetType.Product =>
                context.Items
                    .Where(x => x.ProductId == target.TargetId)
                    .Sum(x => x.Quantity),

            PromotionTargetType.ProductVariant =>
                context.Items
                    .Where(x => x.ProductVariantId == target.TargetId)
                    .Sum(x => x.Quantity),

            PromotionTargetType.Category =>
                context.Items
                    .Where(x => x.CategoryId == target.TargetId)
                    .Sum(x => x.Quantity),

            PromotionTargetType.Tag =>
                context.Items
                    .Where(x => x.TagIds.Contains(target.TargetId))
                    .Sum(x => x.Quantity),

            _ => 0
        };
    }

    private decimal GetTargetAmount(
        PromotionContext context,
        PromotionTargetData target)
    {
        return target.TargetType switch
        {
            PromotionTargetType.Product =>
                context.Items
                    .Where(x => x.ProductId == target.TargetId)
                    .Sum(x => x.Quantity * x.UnitPrice),

            PromotionTargetType.ProductVariant =>
                context.Items
                    .Where(x => x.ProductVariantId == target.TargetId)
                    .Sum(x => x.Quantity * x.UnitPrice),

            PromotionTargetType.Category =>
                context.Items
                    .Where(x => x.CategoryId == target.TargetId)
                    .Sum(x => x.Quantity * x.UnitPrice),

            PromotionTargetType.Tag =>
                context.Items
                    .Where(x => x.TagIds.Contains(target.TargetId))
                    .Sum(x => x.Quantity * x.UnitPrice),

            _ => 0
        };
    }

    private async Task<List<PromotionEvaluateItem>>
    BuildPromotionEvaluateItemsAsync(
        List<OrderItemDto> items)
    {
        var productVariantIds =
            items
                .Select(x => x.ProductVariantId)
                .Distinct()
                .ToList();

        var productVariants =
            await _productVariantRepository
                .GetAllProductVariantByIdsAsync(
                    productVariantIds);

        return productVariants
            .Select(productVariant =>
            {
                var checkoutItem =
                    items.First(
                        x => x.ProductVariantId ==
                             productVariant.Id);

                return new PromotionEvaluateItem
                {
                    ProductVariantId =
                        productVariant.Id,

                    ProductId =
                        productVariant.ProductID,

                    CategoryId =
                        productVariant.Product.CategoryID,

                    TagIds =
                        productVariant.Product.ProductTags
                            .Select(x => x.TagId)
                            .ToList(),

                    UnitPrice =
                        productVariant.Price,

                    Quantity =
                        checkoutItem.Quantity
                };
            })
            .ToList();
    }
    private decimal? InterpretRule(
     PromotionContext context,
     PromotionRuleData rule,
     PromotionTargetData? target)
    {
        if (rule == null) return null;
        return rule.RuleType switch
        {
            PromotionRuleType.OrderSubTotal =>
                context.OrderSubtotal,

            PromotionRuleType.UserRank =>
                context.UserRankPoints,

            PromotionRuleType.Quantity
                when target != null =>
                    GetTargetQuantity(context, target),

            PromotionRuleType.Amount
                when target != null =>
                    GetTargetAmount(context, target),

            _ => null
        };
    }

    // ============================================================
    // USER APPLIED VALIDATION (voucher / coupon)
    // ============================================================
    //
    // Cùng quy tắc với VoucherService/CouponService. Voucher/coupon vừa được
    // user áp dụng mà không hợp lệ -> báo lỗi; cái đã áp dụng trước đó mà nay
    // hết hợp lệ -> bị bỏ khi evaluate lại.

    // Trả PromotionId của voucher / coupon (s15s: để báo vì sao mã vừa áp không có hiệu lực)
    private async Task<int?> EnsureUserImplementationValidAsync(
        PromotionImplementation implementation,
        int userId)
    {
        var now = DateTime.UtcNow;
        int? promotionId = null;

        if (implementation.VoucherId.HasValue)
        {
            var voucher =
                (await _promotionVoucherRepository
                    .GetByVoucherIdsAsync([implementation.VoucherId.Value]))
                .FirstOrDefault()
                ?? throw new NotFoundException("Không tìm thấy voucher.");

            var reason = await GetVoucherInvalidReasonAsync(voucher, userId, now);

            if (reason != null)
                throw new BadRequestException(reason);

            promotionId = voucher.PromotionId;
        }

        if (implementation.CouponId.HasValue)
        {
            var coupon =
                (await _promotionCouponRepository
                    .GetByCouponIdsAsync([implementation.CouponId.Value]))
                .FirstOrDefault()
                ?? throw new NotFoundException("Không tìm thấy coupon.");

            var reason = await GetCouponInvalidReasonAsync(coupon, userId, now);

            if (reason != null)
                throw new BadRequestException(reason);

            promotionId = coupon.PromotionId;
        }

        return promotionId;
    }

    private async Task<string?> GetVoucherInvalidReasonAsync(
        PromotionVoucher voucher,
        int userId,
        DateTime now)
    {
        var userVoucher =
            await _userVoucherRepository.GetByUserIdAndVoucherIdAsync(userId, voucher.Id);

        return VoucherUsabilityRules.GetUnusableReason(voucher, userVoucher, now, _channel.Channel, _channel.OwnUsage.VoucherIds.Contains(voucher.Id));
    }

    private async Task<string?> GetCouponInvalidReasonAsync(
        PromotionCoupon coupon,
        int userId,
        DateTime now)
    {
        if (!coupon.IsActive)
            return "Coupon này đã bị vô hiệu hóa.";

        if (coupon.Promotion == null || !coupon.Promotion.IsActive)
            return "Chương trình khuyến mãi của coupon đã bị vô hiệu hóa.";

        // C2 / C4: kênh của lần tính hiện tại (checkout online / quầy)
        if (!PromotionChannelRules.AppliesTo(coupon.Promotion.Channels, _channel.Channel))
            return PromotionChannelRules.NotForChannelMessage(_channel.Channel);

        if (coupon.StartedAt > now)
            return "Coupon chưa có hiệu lực.";

        if (coupon.EndedAt.HasValue && coupon.EndedAt.Value < now)
            return "Coupon đã hết hạn.";

        // Hủy một dòng tại quầy: lượt của chính đơn đang tính lại không tính (PromotionChannelContext.OwnUsage)
        var own = _channel.OwnUsage.CouponIds.Contains(coupon.Id);
        if (coupon.UsageLimit.HasValue &&
            coupon.UsedCount + coupon.ReservedCount - (own ? 1 : 0) >= coupon.UsageLimit.Value)
            return "Coupon đã hết lượt sử dụng.";

        if (!own && await _promotionCouponRepository.HasUserUsedCouponAsync(coupon.Id, userId))
            return "Bạn đã từng sử dụng coupon này, không thể sử dụng lại.";

        return null;
    }
}