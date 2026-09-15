public class CheckoutPromotionCache
{
    public int PromotionId { set; get; }
    public string PromotionCode { set; get; } = null!;
    public string PromotionName { set; get; } = null!;
    public List<PromotionTargetSnapshotCache> PromotionTargetSnapshotCaches{set;get;} = null!;
    public List<PromotionRuleSnapshotCache> PromotionRuleSnapshotCaches{set;get;} = null!;
    public List<PromotionRewardSnapshotCache> PromotionRewardSnapshotCaches{set;get;} = null!;
    public string? Description { set; get; } = null!;
}