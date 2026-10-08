public class UserAppliedPromotionEvaluationResult
{
    public PromotionEvaluationResultDto Evaluation { get; set; } = new();

    public List<AlignedPromotion> AutoPromotions { get; set; } = [];

    public List<PromotionConflictResult> RemovedPromotions { get; set; } = [];

    public List<AlignedPromotion> ActiveUserPromotions { get; set; } = [];
}