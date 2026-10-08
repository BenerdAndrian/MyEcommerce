public class CouponChange
{
    public CouponChangeType Type { get; set; }

    public int PromotionCouponId { get; set; }

    public int PromotionId { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public string? Message { get; set; }
}