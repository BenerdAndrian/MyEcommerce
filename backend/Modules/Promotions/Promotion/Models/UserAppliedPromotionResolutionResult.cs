public class UserAppliedPromotionResolutionResult
{
    public List<AlignedPromotion> FinalPromotions { get; set; } = [];

    public List<PromotionConflictResult> RemovedPromotions { get; set; } = [];

    public List<AlignedPromotion> ActiveUserPromotions { get; set; } = [];
}

public class PromotionConflictResult
{
    public int PromotionId { get; set; }

    public string PromotionName { get; set; } = string.Empty;

    public int? UserPromotionId { get; set; }

    public string Reason { get; set; } = string.Empty;
}