public class PromotionRuleData
{
    public int Id { get; set; }

    public PromotionRuleType RuleType { get; set; }

    public PromotionOperator Operator { get; set; }

    public string Value { get; set; } = null!;
}