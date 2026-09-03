public class CreatePromotionRuleDto
{
    public PromotionRuleType PromotionRuleType { get; set; }

    public PromotionOperator PromotionOperator { get; set; }

    public decimal Value { get; set; }

    public int? ProductId { get; set; }

    public int? CategoryId { get; set; }
}