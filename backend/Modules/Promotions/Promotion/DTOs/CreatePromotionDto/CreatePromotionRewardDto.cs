public class CreatePromotionRewardDto
{
    public PromotionRewardTypes PromotionRewardTypes { get; set; }

    public decimal? Value { get; set; }

    public int? MaxDiscountAmount { get; set; }

    public int? ProductId { get; set; }

    public int? CategoryId { get; set; }

    public int? ProductQuantity { get; set; }
}