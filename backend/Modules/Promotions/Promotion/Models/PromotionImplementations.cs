public class PromotionImplementation
{
    public int? VoucherId{set;get;}
    public int? CouponId{set;get;}
    // s15c: khách gõ mã coupon thay vì id (CouponCodeResolver đổi sang CouponId trước khi xử lý)
    public string? CouponCode{set;get;}
}