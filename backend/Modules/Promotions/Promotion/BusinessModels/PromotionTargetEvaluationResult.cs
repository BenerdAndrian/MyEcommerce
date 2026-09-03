using es;

public class PromotionTargetEvaluationResult
{
    public PromotionTarget Target{set;get;}=null!;
    public bool IsSatisFied{set;get;}
    public List<PromotionRuleEvaluationResult> RuleResults{set;get;} =null!;
}

