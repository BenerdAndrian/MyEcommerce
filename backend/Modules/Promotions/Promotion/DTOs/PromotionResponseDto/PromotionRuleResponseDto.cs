// Rule chỉ còn điều kiện (Type/Operator/Value);
// đối tượng áp dụng (product/category/tag) nằm ở PromotionTarget.
public class PromotionRuleResponseDto
{
    public int PromotionRuleId { get; set; }

    public PromotionRuleType PromotionRuleType { get; set; }

    public PromotionOperator PromotionOperator { get; set; }

    public string Value { get; set; } = null!;
}
