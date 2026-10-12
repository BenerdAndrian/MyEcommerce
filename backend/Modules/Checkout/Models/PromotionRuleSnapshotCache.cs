public class PromotionRuleSnapshotCache
{
    public int RuleId { get; set; }

    public PromotionRuleType Type { get; set; }

    public string Operator { get; set; } = null!;

    public decimal? Value { get; set; }

    public string? StringValue { get; set; }
}