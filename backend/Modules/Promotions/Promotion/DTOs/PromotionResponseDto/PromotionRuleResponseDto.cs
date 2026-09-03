public class PromotionRuleResponseDto
{
    public int PromotionRuleId { get; set; }

    public PromotionRuleType PromotionRuleType { get; set; }

    public PromotionOperator PromotionOperator { get; set; }

    public PromotionScopes PromotionScope { get; set; }

    public decimal Value { get; set; }

    public int? ProductId { get; set; }

    public string? ProductName { get; set; }

    public int? CategoryId { get; set; }

    public string? CategoryName { get; set; }
}