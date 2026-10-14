public class CreatePromotionRewardDto
{
    public PromotionRewardTypes PromotionRewardTypes { get; set; }
    public RewardApplicationScope RewardApplicationScope{set;get;}

    public decimal? Value { get; set; }

    public int? MaxDiscountAmount { get; set; }

    // Gifting: variant quà tặng (bắt buộc); ProductId suy ra từ variant
    public int? ProductVariantId { get; set; }
    public int? ProductId { get; set; }

    public int? Quantity { get; set; }
}