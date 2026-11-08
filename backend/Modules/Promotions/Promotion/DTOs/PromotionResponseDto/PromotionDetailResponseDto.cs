public class PromotionDetailResponseDto
{
    public int PromotionId { set; get; }
    public string PromotionCode { set; get; } = null!;
    public string PromotionName { set; get; } = null!;
    public string? Description { set; get; } = null!;
    public int? UsageLimit { set; get; }
    public RuleLogicalOperator? LogicalOperator { set; get; }
    public int Priority { set; get; }
    public bool IsStackable { set; get; }
    public PromotionChannels Channels { set; get; }
    public bool IsActive { set; get; }
    public int VoucherCount{set;get;}
    public int VoucherUsedCount{set;get;}
    public int? CouponCount{set;get;}
    public int CouponUsedCount{set;get;}
    public bool unlimitedTimeDays{set;get;}
    public bool IsUserAppliedPromotion{set;get;}
    // Khuyến mãi cần mã nhưng chưa có voucher / coupon nào dùng được → không ai được hưởng
    public bool NeedsActiveCode { set; get; }
    public DateTime StartedAt{set;get;}
    public DateTime? EndedAt{set;get;}
    public DateTime CreatedAt { set; get; }
    public DateTime? UpdatedAt { set; get; }
    public List<VoucherResponseDto> Vouchers{set;get;} =null!;
    public List<CouponResponseDto> Coupons{set;get;} = null!;
    public List<PromotionTargetResponseDto> PromotionTargets { get; set; }
        = [];
    public List<PromotionRuleResponseDto> PromotionRules { get; set; }
        = [];
    public List<PromotionRewardResponseDto> PromotionRewards { get; set; }
        = [];
}