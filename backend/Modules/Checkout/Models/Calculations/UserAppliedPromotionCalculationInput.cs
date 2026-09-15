public class UserAppliedPromotionCalculationInput
{
    public List<CheckoutItem> Items { get; set; } = [];

    public List<CheckoutPromotionCache> Promotions { get; set; } = [];

    public List<UserAppliedPromotionCache> UserAppliedPromotions { get; set; } = [];

    public decimal OrderSubtotal { get; set; }

    public int? UserRankId { get; set; }
}