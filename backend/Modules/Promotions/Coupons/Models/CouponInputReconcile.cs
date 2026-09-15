public class CouponReconcileInput
{
    public int CouponId { get; set; }
    public int PromotionId { get; set; }
    public string Code { get; set; } = null!;
}