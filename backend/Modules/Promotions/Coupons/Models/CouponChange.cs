public class CouponChange
{
    public CheckoutChangeType Type { get; set; }

    public int CouponId { get; set; }

    public int PromotionId { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public string? Message { get; set; }
}
