public class CreatePromotionRewardDto
{
    public PromotionRewardTypes PromotionRewardTypes { get; set; }
    public RewardApplicationScope RewardApplicationScope{set;get;}

    public decimal? Value { get; set; }

    public int? MaxDiscountAmount { get; set; }

    public int? ProductId { get; set; }

    public int? Quantity { get; set; }
}