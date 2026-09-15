public class PromotionRewardSnapshotCache
{
    public int PromotionId { set; get; }
    public PromotionRewardTypes PromotionRewardTypes { set; get; }
    public decimal? Value { set; get; }
    public int? MaxDiscountAmount { set; get; }
    //id product tặng kèm
    public int? ProductId { set; get; }

    public int? CategoryId { set; get; }
    public int? ProductQuantity { set; get; }

}