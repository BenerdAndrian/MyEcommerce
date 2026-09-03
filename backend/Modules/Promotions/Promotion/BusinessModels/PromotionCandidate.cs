using es;

public class PromotionCandidate
{
    public Promotion Promotion { get; init; } = null!;

    public List<PromotionTarget> MatchedTargets { get; init; } = [];
}