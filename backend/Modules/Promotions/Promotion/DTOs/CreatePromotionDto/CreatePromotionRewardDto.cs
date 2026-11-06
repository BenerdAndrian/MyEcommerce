public class CreatePromotionRewardDto
{
    public PromotionRewardTypes PromotionRewardTypes { get; set; }
    public RewardApplicationScope RewardApplicationScope{set;get;}

    public decimal? Value { get; set; }

    public int? MaxDiscountAmount { get; set; }

    // Gifting: FixedVariant → ProductVariantId (ProductId suy ra từ variant); AnyVariantOfProduct → ProductId;
    // SamePurchasedVariant → không chọn hàng (quà = phiên bản khách mua, cần đối tượng khuyến mãi)
    public int? ProductVariantId { get; set; }
    public int? ProductId { get; set; }

    public int? Quantity { get; set; }

    public GiftMode GiftMode { get; set; }
    // Lặp theo bội số điều kiện số lượng / số tiền (mua 5 tặng 1 → mua 10 tặng 2)
    public bool GiftRepeatPerMultiple { get; set; }
}