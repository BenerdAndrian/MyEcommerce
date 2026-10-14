using System.Globalization;
using es;

// Chụp snapshot Promotion (rule/reward/target) vào checkout cache
// cho voucher/coupon user áp dụng.
public static class PromotionSnapshotMapper
{
    public static UserAppliedPromotionCache ToUserAppliedCache(PromotionCoupon coupon)
    {
        var cache = new UserAppliedPromotionCache
        {
            PromotionId = coupon.PromotionId,
            CouponId = coupon.Id,
            Code = coupon.Code,
            Description = coupon.Description,
            StartedAt = coupon.StartedAt,
            EndedAt = coupon.EndedAt ?? DateTime.MaxValue,
            IsActive = coupon.IsActive,
            UsedCount = coupon.UsedCount,
            UsageLimit = coupon.UsageLimit
        };

        FillPromotionSnapshots(cache, coupon.Promotion);

        return cache;
    }

    public static UserAppliedPromotionCache ToUserAppliedCache(PromotionVoucher voucher)
    {
        var cache = new UserAppliedPromotionCache
        {
            PromotionId = voucher.PromotionId,
            VoucherId = voucher.Id,
            Code = voucher.VoucherCode,
            VoucherName = voucher.VoucherName,
            VoucherCode = voucher.VoucherCode,
            Description = voucher.Description,
            StartedAt = voucher.StartedAt,
            EndedAt = voucher.EndedAt ?? DateTime.MaxValue,
            ValidTimeDays = voucher.ValidTimeDays.HasValue
                ? (int)voucher.ValidTimeDays.Value.TotalDays
                : 0,
            IsActive = voucher.IsActive,
            UsedCount = voucher.UsedCount,
            ReserveQuantity = voucher.ReserveQuantity,
            UsageLimit = voucher.UsageLimit
        };

        FillPromotionSnapshots(cache, voucher.Promotion);

        return cache;
    }

    private static void FillPromotionSnapshots(
        UserAppliedPromotionCache cache,
        Promotion? promotion)
    {
        if (promotion == null)
            return;

        cache.PromotionRuleSnapshotCaches = promotion.PromotionRules
            .Select(rule => new PromotionRuleSnapshotCache
            {
                RuleId = rule.Id,
                Type = rule.PromotionRuleType,
                Operator = rule.PromotionOperator.ToString(),
                Value = decimal.TryParse(
                    rule.Value,
                    NumberStyles.Number,
                    CultureInfo.InvariantCulture,
                    out var number)
                    ? number
                    : null,
                StringValue = rule.Value
            })
            .ToList();

        cache.PromotionRewardSnapshotCaches = promotion.PromotionRewards
            .Select(reward => new PromotionRewardSnapshotCache
            {
                RewardId = reward.Id,
                Type = reward.PromotionRewardTypes,
                Value = reward.Value ?? 0,
                MaxDiscountAmount = reward.MaxDiscountAmount,
                Scope = reward.RewardApplicationScope ?? RewardApplicationScope.Total
            })
            .ToList();

        cache.PromotionTargetSnapshotCaches = promotion.PromotionTargets
            .Select(target => new PromotionTargetSnapshotCache
            {
                TargetId = target.Id,
                Type = target.TargetType,
                ProductId = target.ProductId,
                ProductVariantId = target.ProductVariantId,
                CategoryId = target.CategoryId,
                TagId = target.TagId
            })
            .ToList();
    }
}
