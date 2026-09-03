using System.Numerics;
using es;
using Microsoft.AspNetCore.Http.HttpResults;
using Newtonsoft.Json;
using Azure.Core.Serialization;
using System.Data;
using Microsoft.IdentityModel.Tokens;

public class PromotionEngine : IPromotionEngine
{
    private readonly IPromotionService _promotionService;
    public PromotionEngine(List<CheckoutItem> items, List<>) { }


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
    private List<AlignedPromotion> GetAlignedAutoPromotions(
        PromotionContext context,
        List<PromotionEvaluationResult> evaluations)
    {
        var result = new List<AlignedPromotion>();

        foreach (var evaluation in evaluations)
        {
            var promotion = evaluation.Promotion;

            var matchedItems = context.Items
                .Where(item =>
                    promotion.PromotionTargets.Count == 0 ||
                    promotion.PromotionTargets.Any(target =>
                        IsTargetMatched(target, item)))
                .ToList();

            result.Add(new AlignedPromotion
            {
                Evaluation = evaluation,
                Items = matchedItems
            });
        }

        return result;
    }
    private bool IsTargetMatched(
        PromotionTarget target,
        PromotionContextItem item)
    {
        return target.TargetType switch
        {
            PromotionTargetType.Product =>
                target.ProductId == item.ProductId,

            PromotionTargetType.ProductVariant =>
                target.ProductVariantId == item.ProductVariantId,

            PromotionTargetType.Category =>
                target.CategoryId == item.CategoryId,

            PromotionTargetType.Tag =>
                target.TagId.HasValue &&
                item.TagIds.Contains(target.TagId.Value),

            _ => false
        };
    }
    private List<AlignedPromotion> HandledConflictedPromotions(
    List<AlignedPromotion> promotions)
    {
        return promotions
            .GroupBy(x => x.Items
                .Select(i => i.ProductVariantId)
                .OrderBy(id => id)
                .FirstOrDefault())
            .Select(group =>
                group
                    .OrderByDescending(x => x.Evaluation.Promotion.Priority)
                    .ThenByDescending(x =>
                        GetTargetSpecificity(
                            x.Evaluation.Promotion))
                    .ThenByDescending(x =>
                        x.Evaluation.Promotion.PromotionId)
                    .First())
            .ToList();
    }
    private int GetTargetSpecificity(Promotion promotion)
    {
        if (promotion.PromotionTargets.Any(x =>
            x.TargetType == PromotionTargetType.ProductVariant))
            return 4;

        if (promotion.PromotionTargets.Any(x =>
            x.TargetType == PromotionTargetType.Product))
            return 3;

        if (promotion.PromotionTargets.Any(x =>
            x.TargetType == PromotionTargetType.Category))
            return 2;

        if (promotion.PromotionTargets.Any(x =>
            x.TargetType == PromotionTargetType.Tag))
            return 1;

        return 0;
    }
    private List<PromotionEvaluateResultDto> AppliedPromotionCheckoutData(
      List<AlignedPromotion> promotions,
      List<OrderItemDto> items)
    {
        var result = new List<PromotionEvaluateResultDto>();

        foreach (var item in items)
        {
            var matchedContextItem = promotions
                .SelectMany(x => x.Items)
                .FirstOrDefault(x =>
                    x.ProductVariantId == item.ProductVariantId);

            if (matchedContextItem == null)
            {
                result.Add(new PromotionEvaluateResultDto
                {
                    ProductVariantId = item.ProductVariantId,
                    Quantity = item.Quantity,
                    OriginalAmount = 0,
                    DiscountAmount = 0,
                    FinalAmount = 0,
                    Promotions = []
                });

                continue;
            }

            var originalAmount =
                matchedContextItem.UnitPrice * item.Quantity;

            var discountAmount = 0m;

            var appliedPromotions = new List<PromotionResultDto>();

            foreach (var promotion in promotions)
            {
                var isMatched = promotion.Items.Any(x =>
                    x.ProductVariantId == item.ProductVariantId);

                if (!isMatched)
                    continue;

                var promotionDiscount = 0m;

                var rewardResults = new List<PromotionRewardResultDto>();

                foreach (var reward in promotion.Evaluation.Promotion.PromotionRewards)
                {
                    var discount = CalculateReward(
                        reward,
                        matchedContextItem,
                        item.Quantity);

                    promotionDiscount += discount;

                    rewardResults.Add(new PromotionRewardResultDto
                    {
                        PromotionRewardId = reward.PromotionRewardId,
                        RewardType = reward.PromotionRewardTypes,
                        DiscountAmount = discount
                    });
                }

                discountAmount += promotionDiscount;

                appliedPromotions.Add(new PromotionResultDto
                {
                    PromotionId =
                        promotion.Evaluation.Promotion.PromotionId,

                    PromotionName =
                        promotion.Evaluation.Promotion.PromotionName,

                    DiscountAmount = promotionDiscount,

                    Rewards = rewardResults
                });
            }

            discountAmount = Math.Min(
                discountAmount,
                originalAmount);

            result.Add(new PromotionEvaluateResultDto
            {
                ProductVariantId = item.ProductVariantId,
                Quantity = item.Quantity,

                OriginalAmount = originalAmount,

                DiscountAmount = discountAmount,

                FinalAmount =
                    originalAmount - discountAmount,

                Promotions = appliedPromotions
            });
        }

        return result;
    }
    private decimal CalculateReward(
        PromotionReward reward,
        PromotionContextItem item,
        int quantity)
    {
        var amount = item.UnitPrice * quantity;
        var value = (decimal)reward.Value;

        return reward.PromotionRewardTypes switch
        {
            PromotionRewardTypes.discountPercentageOnSingle =>
                amount * value / 100m,

            PromotionRewardTypes.DiscountFixedPriceOnSingle =>
                Math.Min(amount, value),

            PromotionRewardTypes.DiscountPercentageOnTotal =>
                amount * value / 100m,

            PromotionRewardTypes.DiscountFixedPriceOnTotal =>
                Math.Min(amount, value),

            _ => 0m
        };
    }

    public async Task<List<PromotionEvaluateResultDto>> EvaluateAsync(
      List<OrderItemDto> items,
      int userId)
    {
        // 1. Prepare context
        var promotionContext =
            await _promotionService.PreparePromotionContext(
                items,
                userId);

        // 2. Prepare target information
        var targetItems =
            await _promotionService.PrepareTargetItems(
                items);

        // 3. Find candidates
        var promotionCandidates =
            await _promotionService.GetPromotionCandidates(
                targetItems);

        // 4. Evaluate rules
        var evaluations = promotionCandidates
            .Select(candidate =>
                EvaluatePromotion(
                    promotionContext,
                    candidate))
            .Where(result => result.IsSatisfied)
            .ToList();

        // 5. Align promotion -> checkout items
        var alignedPromotions =
            GetAlignedAutoPromotions(
                promotionContext,
                evaluations);

        // 6. Resolve conflicts
        var handledConflictedPromotions =
            HandledConflictedPromotions(
                alignedPromotions);

        // 7. Apply rewards
        return AppliedPromotionCheckoutData(
            handledConflictedPromotions,
            items);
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

        // Promotion không có target
        if (candidate.MatchedTargets.Count == 0)
        {
            var ruleResults = promotion.PromotionRules
                .Select(rule =>
                    EvaluateRule(
                        rule,
                        context,
                        null))
                .ToList();

            var isSatisfied =
      EvaluateLogicalOperator(
          promotion.LogicalOperator,
          ruleResults.Select(x => x.IsSatisfied));

            return new PromotionEvaluationResult
            {
                Promotion = promotion,
                IsSatisfied = isSatisfied,
                RuleResults = ruleResults,
                TargetResults = []
            };
        }

        // Promotion có target
        var targetResults = candidate.MatchedTargets
            .Select(target =>
                EvaluateTarget(
                    context,
                    promotion,
                    target))
            .ToList();

        // Chỉ cần một target match và thỏa rule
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
     Promotion promotion,
     PromotionTarget target)
    {
        var ruleResults = promotion.PromotionRules
            .Select(rule =>
                EvaluateRule(
                    rule,
                    context,
                    target))
            .ToList();

        var isSatisfied =
            EvaluateLogicalOperator(
                promotion.LogicalOperator,
                ruleResults.Select(x => x.IsSatisfied));

        return new PromotionTargetEvaluationResult
        {
            Target = target,
            IsSatisFied = isSatisfied,
            RuleResults = ruleResults
        };
    }

    private bool EvaluateLogicalOperator(
        RuleLogicalOperator logicalOperator,
        IEnumerable<bool> results)
    {
        return logicalOperator switch
        {
            RuleLogicalOperator.And =>
                results.All(x => x),

            RuleLogicalOperator.Or =>
                results.Any(x => x),

            _ => false
        };
    }

    private PromotionRuleEvaluationResult EvaluateRule(
    PromotionRule rule,
    PromotionContext context,
    PromotionTarget? target)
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
            rule.PromotionOperator,
            expectedValue);

        return new PromotionRuleEvaluationResult
        {
            Rule = rule,
            ActualValue = actualValue,
            IsSatisfied = isSatisfied
        };
    }
    
    private decimal GetProductVariantQuantity(
        PromotionContext context,
        PromotionTarget target)
    {
        if (!target.ProductVariantId.HasValue)
            return 0;

        return context.Items
            .Where(x =>
                x.ProductVariantId ==
                target.ProductVariantId.Value)
            .Sum(x => x.Quantity);
    }
    private decimal GetProductVariantAmount(
        PromotionContext context,
        PromotionTarget target)
    {
        if (!target.ProductVariantId.HasValue)
            return 0;

        return context.Items
            .Where(x =>
                x.ProductVariantId ==
                target.ProductVariantId.Value)
            .Sum(x => x.Quantity * x.UnitPrice);
    }

    private decimal GetProductQuantity(
     PromotionContext context,
     PromotionTarget target)
    {
        if (!target.ProductId.HasValue)
            return 0;

        return context.Items
            .Where(x =>
                x.ProductId == target.ProductId.Value)
            .Sum(x => x.Quantity);
    }

    private decimal GetProductAmount(
     PromotionContext context,
     PromotionTarget target)
    {
        if (!target.ProductId.HasValue)
            return 0;

        return context.Items
            .Where(x =>
                x.ProductId == target.ProductId.Value)
            .Sum(x =>
                x.Quantity * x.UnitPrice);
    }

    private decimal GetCategoryQuantity(
     PromotionContext context,
     PromotionTarget target)
    {
        if (!target.CategoryId.HasValue)
            return 0;

        return context.Items
            .Where(x =>
                x.CategoryId == target.CategoryId.Value)
            .Sum(x => x.Quantity);
    }

    private decimal GetCategoryAmount(
     PromotionContext context,
     PromotionTarget target)
    {
        if (!target.CategoryId.HasValue)
            return 0;

        return context.Items
            .Where(x =>
                x.CategoryId == target.CategoryId.Value)
            .Sum(x =>
                x.Quantity * x.UnitPrice);
    }

    private decimal? InterpretRule(
      PromotionContext context,
      PromotionRule rule,
      PromotionTarget? target)
    {
        return rule.PromotionRuleType switch
        {
            PromotionRuleType.OrderSubTotal =>
                context.OrderSubtotal,

            PromotionRuleType.UserRank =>
                context.UserRank,

            PromotionRuleType.ProductQuantity
                when target != null =>
                    GetProductQuantity(context, target),

            PromotionRuleType.ProductAmount
                when target != null =>
                    GetProductAmount(context, target),

            PromotionRuleType.ProductVariantQuantity
                when target != null =>
                    GetProductVariantQuantity(context, target),

            PromotionRuleType.ProductVariantAmount
                when target != null =>
                    GetProductVariantAmount(context, target),

            PromotionRuleType.CategoryQuantity
                when target != null =>
                    GetCategoryQuantity(context, target),

            PromotionRuleType.CategoryAmount
                when target != null =>
                    GetCategoryAmount(context, target),

            _ => null
        };
    }
}