public class PromotionRewardResponseDto
{
    public int PromotionRewardId { get; set; }

    public PromotionRewardTypes PromotionRewardTypes { get; set; }

    public decimal? Value { get; set; }

    public int? MaxDiscountAmount { get; set; }

    public int? ProductId { get; set; }

    public string? ProductName { get; set; }

    public int? CategoryId { get; set; }

    public string? CategoryName { get; set; }

    public int? ProductQuantity { get; set; }
}