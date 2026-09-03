using es;

public class PromotionEvaluateResultDto
{
    public int ProductVariantId { get; set; }

    public decimal OriginalAmount { get; set; }
    public int Quantity { get; set; }

    public decimal DiscountAmount { get; set; }

    public decimal FinalAmount { get; set; }

    public List<PromotionResultDto> Promotions { get; set; } = [];
}

public class PromotionResultDto
{
    public int PromotionId { get; set; }

    public string PromotionName { get; set; } = null!;

    public decimal DiscountAmount { get; set; }

    public List<PromotionRewardResultDto> Rewards { get; set; } = [];
}

public class PromotionRewardResultDto
{
    public int PromotionRewardId { get; set; }

    public PromotionRewardTypes RewardType { get; set; }

    public decimal DiscountAmount { get; set; }
}