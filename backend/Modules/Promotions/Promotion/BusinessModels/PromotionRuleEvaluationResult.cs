using es;

public class PromotionRuleEvaluationResult
{
    public PromotionRuleData? Rule{set;get;}
    public decimal? ActualValue{set;get;}
    public bool IsSatisfied{set;get;}
}

public class PromotionEvaluationResult
{
    public int PromotionId { get; set; }

    public PromotionData Promotion { get; set; } = null!;

    public bool IsSatisfied { get; set; }

    public List<PromotionTargetEvaluationResult> TargetResults { get; set; } = [];

    public List<PromotionRuleEvaluationResult> RuleResults { get; set; } = [];
}

public class PromotionData
{
    public int Id { get; set; }

    public string Name { get; set; } = null!;

    public int Priority { get; set; }

    public bool IsStackable { get; set; }
    
    public RuleLogicalOperator RuleLogicalOperator{set;get;}
    public List<PromotionTargetData> Targets { get; set; } = [];
    public List<PromotionRuleData> Rules{set;get;} = [];

    public List<PromotionRewardData> Rewards { get; set; } = [];
}