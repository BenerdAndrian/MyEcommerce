using es;

public class PromotionCandidate
{
    public PromotionData Promotion { get; init; } = null!;

    public List<PromotionTargetData> MatchedTargets { get; init; } = [];
}