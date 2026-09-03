public class CouponResponseDetailDto
{
    public int PromotionCouponId { set; get; }
    public int PromotionId { set; get; }
    public string Code { set; get; } = null!;
    public int? UsageLimit { set; get; }
    public int? UsedCount { set; get; } = 0;
    public string Description { set; get; } = null!;
    public DateTime StartedAt { set; get; }
    public DateTime EndedAt { set; get; }
    public bool IsActive { set; get; } = true;
    public List<UserCouponDto> Users { set; get; } = null!;
}

public class UserCouponDto
{
    public int UserId { set; get; }
    public int Username { set; get; }
    public string AvatarUrl { set; get; } = null!;

}