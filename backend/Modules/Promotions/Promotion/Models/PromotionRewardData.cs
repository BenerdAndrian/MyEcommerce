public class PromotionRewardData
{
    public int Id { get; set; }

    public PromotionRewardTypes RewardType { get; set; }
    public RewardApplicationScope? RewardApplicationScope{set;get;}

    public decimal Value { get; set; }
    public decimal? MaxDiscountValue{set;get;}
    public ShippingPromotion? ShippingPromotion{set;get;}
    public Reward? Gift{set;get;}
}

public class Reward
{
    // SamePurchasedVariant: 0 / 0 (lấy theo dòng khách mua); AnyVariantOfProduct: ProductVariantId = 0
    public int ProductId{set;get;}
    public int ProductVariantId{set;get;}
    public GiftMode Mode{set;get;}
    public bool RepeatPerMultiple{set;get;}
    public int Quantity{set;get;}
}