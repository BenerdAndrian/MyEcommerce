public class CartCalculationResponseDto
{
    public List<PromotionItemEvaluateResultDto> Items { get; set; } = [];

    public OrderPromotionEvaluateResultDto Order { get; set; } = null!;

    public decimal TotalDiscountAmount { get; set; }

    public decimal DiscountOnShipping { get; set; }

    public bool FreeShipping { get; set; }

    public List<PromotionRewardResultDto> OrderRewards { get; set; } = [];

    public List<CartAppliedPromotionDto> AppliedPromotions { get; set; } = [];

    public List<CartRemovedPromotionDto> RemovedPromotions { get; set; } = [];

    public DateTime CalculatedAt { get; set; }
}
public class CartAppliedPromotionDto
{
    public int PromotionId { get; set; }

    public string PromotionName { get; set; } = string.Empty;

    public int Priority { get; set; }

    public bool IsStackable { get; set; }
}
public class CartRemovedPromotionDto
{
    public int PromotionId { get; set; }

    public string PromotionName { get; set; } = string.Empty;

    public int? VoucherId { get; set; }

    public int? CouponId { get; set; }

    public string Reason { get; set; } = string.Empty;
}