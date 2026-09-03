public class UpdateCouponDto
{
    public int PromotionCouponId { set; get; }
    public int PromotionId { set; get; }
    public string Code { set; get; } = null!;
    public int? UsageLimit { set; get; }
    public string? Description{set;get;}
    public DateTime StartedAt { set; get; }
    public DateTime? EndedAt { set; get; }
    public bool IsActive { set; get; } = true;
}