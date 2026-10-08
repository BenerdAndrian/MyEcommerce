public class CouponReconcileInput
{
    public int PromotionCouponId { get; set; }

    public int PromotionId { get; set; }

    public string Code { get; set; } = null!;

    public string Description { get; set; } = null!;

    public int? UsageLimit { get; set; }

    public int UsedCount { get; set; }

    public DateTime StartedAt { get; set; }

    public DateTime? EndedAt { get; set; }

    public bool IsActive { get; set; }
}