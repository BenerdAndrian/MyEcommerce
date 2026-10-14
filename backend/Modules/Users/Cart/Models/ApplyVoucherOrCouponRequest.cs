public class ApplyVoucherOrCouponRequest
{
    // Voucher/Coupon user đã áp dụng trước đó
    public List<PromotionImplementation> Implementations { get; set; } = [];

    public PromotionImplementation NewImplementation { get; set; } = null!;
}
