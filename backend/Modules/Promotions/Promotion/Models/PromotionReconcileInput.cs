public class PromotionReconcileInput
{
    public int PromotionId { get; set; }

    public bool IsActive { get; set; }

    public DateTime StartDate { get; set; }

    public DateTime EndDate { get; set; }

    public int? UsageLimit { get; set; }

    public int UsedCount { get; set; }

    public int Priority { get; set; }

    public bool IsStackable { get; set; }

    public List<PromotionRuleSnapshot> Rules { get; set; } = [];

    public List<PromotionRewardSnapshot> Rewards { get; set; } = [];

    public List<PromotionTargetSnapshot> Targets { get; set; } = [];
}