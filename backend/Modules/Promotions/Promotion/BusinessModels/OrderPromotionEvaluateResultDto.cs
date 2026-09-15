public class OrderPromotionEvaluateResultDto
{
    public decimal OriginalAmount { get; set; }

    public decimal DiscountAmount { get; set; }

    public decimal FinalAmount { get; set; }

    public List<PromotionResultDto> Promotions { get; set; } = [];
}