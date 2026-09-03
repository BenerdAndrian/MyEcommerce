using es;

public class PromotionRuleEvaluationResult
{
    public PromotionRule? Rule{set;get;}
    public decimal? ActualValue{set;get;}
    public bool IsSatisfied{set;get;}
}

public class PromotionEvaluationResult
{
    public Promotion Promotion { get; set; } = null!;

    public bool IsSatisfied { get; set; }

    public List<PromotionTargetEvaluationResult> TargetResults { get; set; } = [];

    public List<PromotionRuleEvaluationResult> RuleResults { get; set; } = [];
}