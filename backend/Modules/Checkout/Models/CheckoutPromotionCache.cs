public class CheckoutPromotionCache
{
    public int PromotionId { get; set; }

    public string PromotionCode { get; set; } = null!;

    public string PromotionName { get; set; } = null!;

    public string? Description { get; set; }

    public bool IsActive { get; set; }

    public DateTime StartDate { get; set; }

    public DateTime EndDate { get; set; }

    public int? UsageLimit { get; set; }

    public int UsedCount { get; set; }

    public int Priority { get; set; }

    public bool IsStackable { get; set; }

    public List<PromotionRuleSnapshotCache> Rules { get; set; } = [];

    public List<PromotionRewardSnapshotCache> Rewards { get; set; } = [];

    public List<PromotionTargetSnapshotCache> Targets { get; set; } = [];
}