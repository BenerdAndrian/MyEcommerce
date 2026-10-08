public class PromotionSnapshot
{
    public int PromotionId { get; set; }

    public string Name { get; set; } = null!;

    public bool IsActive { get; set; }
    public bool IsStackable { get; set; }
    public int Priority { get; set; }

    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }

    public List<PromotionRuleSnapshot> Rules { get; set; } = [];
    public List<PromotionTargetSnapshot> Targets { get; set; } = [];
    public List<PromotionRewardSnapshot> Rewards { get; set; } = [];
}