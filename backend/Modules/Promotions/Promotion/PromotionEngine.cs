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
    public PromotionEngine(List<CheckoutItem> items)
    {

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
    private List<AlignedPromotion> GetAlignedAutoPromotions(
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

        foreach (var promotion in orderOnlyPromotions)
        {
            var promotionId =
                promotion.Evaluation.Promotion.Id;

            result[promotionId] = promotion;
        }

        foreach (var promotion in globalPromotions)
        {
            var promotionId = promotion.Evaluation.Promotion.Id;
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
                        BuildRewardResult(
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

            foreach (var reward in
                promotion.Evaluation.Promotion.Rewards)
            {
                var rewardResult =
                    BuildOrderRewardResult(
                        reward,
                        orderOriginalAmount);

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

        return result;
    }

    private PromotionRewardResultDto BuildOrderRewardResult(
        PromotionRewardData reward,
        decimal orderOriginalAmount)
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
            PromotionRewardTypes.Gifting)
        {
            result.Gift = new RewardResultDto
            {
                ProductId = reward.Gift.ProductId,
                Quantity = reward.Gift.Quantity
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
            PromotionRewardTypes.Gifting)
        {
            result.Gift = new RewardResultDto
            {
                ProductId = reward.Gift.ProductId,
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

    public async Task<PromotionEvaluationResultDto> EvaluateAsync(
    List<OrderItemDto> items,
    int userId)
    {
        // 1. Load ProductVariant một lần
        var productVariantIds = items
            .Select(x => x.ProductVariantId)
            .Distinct()
            .ToList();

        var productVariants =
            await _productVariantRepository.GetAllProductVariantByIdsAsync(
                productVariantIds);

        // 2. Build PromotionEvaluateItem

        var promotionEvaluateItems = productVariants
            .Select(productVariant =>
            {
                var checkoutItem = items.First(x =>
                    x.ProductVariantId == productVariant.Id);

                return new PromotionEvaluateItem
                {
                    ProductVariantId = productVariant.Id,
                    ProductId = productVariant.ProductID,
                    CategoryId = productVariant.Product.CategoryID,
                    TagIds = productVariant.Product.ProductTags.Select(x => x.TagId).ToList(),
                    UnitPrice = productVariant.Price,
                    Quantity = checkoutItem.Quantity
                };
            })
            .ToList();

        // 3. Prepare promotion context
        var promotionContext =
            await _promotionService.PreparePromotionContext(
                promotionEvaluateItems,
                userId);

        // 4. Prepare target information
        var targetItems =
            await _promotionService.PrepareTargetItems(
                promotionEvaluateItems);

        // 5. Find candidate promotions
        var promotionCandidates =
            await _promotionService.GetPromotionCandidates(
                targetItems);

        // 6. Evaluate promotion rules
        var evaluations = promotionCandidates
            .Select(candidate =>
                EvaluatePromotion(
                    promotionContext,
                    candidate))
            .Where(result => result.IsSatisfied)
            .ToList();

        // 7. Align promotion -> items
        var alignedPromotions =
            GetAlignedAutoPromotions(
                promotionContext,
                evaluations);

        // 8. Resolve stacking / conflicts
        var handledConflictedPromotions =
            HandleConflictedPromotions(
                alignedPromotions);

        // 9. Calculate applied promotion results
        return await AppliedPromotionCheckoutData(
            handledConflictedPromotions,
            promotionEvaluateItems);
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

        if (!decimal.TryParse(
                rule.Value,
                out var expectedValue))
        {
            throw new BadRequestException(
                $"Giá trị '{rule.Value}' của PromotionRule không hợp lệ.");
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
                context.UserRank,

            PromotionRuleType.Quantity
                when target != null =>
                    GetTargetQuantity(context, target),

            PromotionRuleType.Amount
                when target != null =>
                    GetTargetAmount(context, target),

            _ => null
        };
    }
}