public class OrderPromotionSnapshotResponseDto
{
    public int OrderPromotionId { set; get; }
    public int OrderId { set; get; }
    public int PromotionId { set; get; }
    public int? PromotionVoucherId { set; get; }
    public string? VoucherName { set; get; } = null!;
    public string? VoucherCode { set; get; } = null!;
    public int? PromotionCouponId { set; get; }
    public string? CouponName { set; get; } = null!;
    public string? CouponCode { set; get; } = null!;
    public int PromotionRewardId { set; get; }
    public decimal DiscountValue { set; get; }
    public int? ProductId { set; get; }
    public string? ProductName { get; set; }
    public string? ProductSKU { get; set; }
    public int? Quantity { set; get; }
    public DateTime AppliedAt { set; get; }
}