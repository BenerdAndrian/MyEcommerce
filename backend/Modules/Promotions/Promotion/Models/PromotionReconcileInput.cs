public class PromotionReconcileInput
{
    public int PromotionId { get; set; }

    public List<int> ProductVariantIds { get; set; } = [];

    public decimal OrderSubtotal { get; set; }

    public int? UserRankId { get; set; }
}