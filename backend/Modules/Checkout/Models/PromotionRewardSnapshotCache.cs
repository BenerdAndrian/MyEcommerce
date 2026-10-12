public class PromotionRewardSnapshotCache
{
    public int RewardId { get; set; }

    public PromotionRewardTypes Type { get; set; }

    public decimal Value { get; set; }

    public decimal? MaxDiscountAmount { get; set; }

    public RewardApplicationScope Scope { get; set; }

    public int? GiftProductVariantId { get; set; }
}