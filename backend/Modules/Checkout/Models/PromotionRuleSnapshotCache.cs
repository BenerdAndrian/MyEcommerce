public class PromotionRuleSnapshotCache
{
    public int PromotionId { set; get; }
    public PromotionRuleType PromotionRuleType { set; get; }
    public PromotionOperator PromotionOperator { set; get; }
    public string Value { set; get; } = null!;

    // các field thực sự cần để evaluate
}