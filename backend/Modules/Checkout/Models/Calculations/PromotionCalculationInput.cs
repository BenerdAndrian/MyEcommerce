public class PromotionCalculationInput
{
    public List<CheckoutItem> Items { get; set; } = [];

    public int? UserRankId { get; set; }

    public decimal OrderSubtotal { get; set; }
}