public class UpdatePromotionRuleDto
{
    public RuleLogicalOperator LogicalOperator{set;get;}
    public List<UpdatePartialPromotionRuleDto> PromotionRules { set; get; } = null!;
}

public class UpdatePartialPromotionRuleDto
{
    public PromotionRuleType PromotionRuleType { set; get; }
    public PromotionOperator PromotionOperator { set; get; }
    public decimal Value { set; get; }
    public int? ProductId { set; get; }
    public int? CategoryId { set; get; }
}
