using System.ComponentModel.DataAnnotations;

public class CreatePromotionDto
{
    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string PromotionCode { get; set; } = null!;

    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string PromotionName { get; set; } = null!;

    [StringLength(200, MinimumLength = 1)]
    public string? Description { get; set; }

    public bool IsUserAppliedPromotion { get; set; }

    public bool IsUnlimitedValidationTime { get; set; }

    public RuleLogicalOperator? LogicalOperator { get; set; }

    public int? UsageLimit { get; set; }

    public int Priority { get; set; }

    public bool IsStackable { get; set; }
    // C2: 1 Online, 2 Cửa hàng, 3 cả hai (bỏ trống = cả hai)
    public PromotionChannels? Channels { get; set; }

    public bool IsActive { get; set; }

    public DateTime StartedAt { get; set; }

    public DateTime? EndedAt { get; set; }

    public List<CreatePromotionRuleDto>? PromotionRules { get; set; }
        = [];

    public List<CreatePromotionRewardDto> PromotionRewards { get; set; }
        = [];

         public List<CreatePromotionTargetDto> PromotionTargets { get; set; }
        = [];
}