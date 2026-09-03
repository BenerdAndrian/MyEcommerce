public class UpdatePromotionDto
{
    public string PromotionCode { get; set; } = null!;
    public string PromotionName { get; set; } = null!;
    public string? Description { get; set; }

    public RuleLogicalOperator? LogicalOperator { get; set; }

    public int? UsageLimit { get; set; }
    public int Priority { get; set; }

    public bool IsStackable { get; set; }
    public bool IsActive { get; set; }
    public bool IsUnlimitedValidationTime { set; get; }
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }


    public List<CreatePromotionRuleDto>? PromotionRules { get; set; }
        = [];

    public List<CreatePromotionRewardDto> PromotionRewards { get; set; }
        = [];
    public List<CreatePromotionTargetDto> PromotionTargets { get; set; }
   = [];
}