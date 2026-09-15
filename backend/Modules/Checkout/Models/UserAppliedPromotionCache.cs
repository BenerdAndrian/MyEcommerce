public class UserAppliedPromotionCache
{
    public int PromotionId { get; set; }

    public int? VoucherId { get; set; }

    public int? CouponId { get; set; }

    public string Code { get; set; } = null!;
     public List<PromotionTargetSnapshotCache> PromotionTargetSnapshotCaches{set;get;} = null!;
    public List<PromotionRuleSnapshotCache> PromotionRuleSnapshotCaches{set;get;} = null!;
    public List<PromotionRewardSnapshotCache> PromotionRewardSnapshotCaches{set;get;} = null!;
}