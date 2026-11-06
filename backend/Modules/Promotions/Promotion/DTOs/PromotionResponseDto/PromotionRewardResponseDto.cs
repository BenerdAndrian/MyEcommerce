public class PromotionRewardResponseDto
{
    public int PromotionRewardId { get; set; }

    public PromotionRewardTypes PromotionRewardTypes { get; set; }

    public decimal? Value { get; set; }

    public decimal? MaxDiscountAmount { get; set; }

    // Áp trên tổng / từng sản phẩm: màn sửa cần giá trị này (thiếu → sửa khuyến mãi làm mất phạm vi đã chọn)
    public RewardApplicationScope? RewardApplicationScope { get; set; }

    // Quà tặng (sản phẩm + số lượng)
    public int? ProductVariantId { get; set; }
    public int? ProductId { get; set; }

    public string? ProductName { get; set; }

    public int? ProductQuantity { get; set; }

    public GiftMode GiftMode { get; set; }
    public bool GiftRepeatPerMultiple { get; set; }
}
