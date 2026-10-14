public class CartCalculationCache
{
    public int UserId { get; set; }

    // Auto promotions đã được evaluate ở lần calculation gần nhất.
    // Được reuse khi user apply Voucher/Coupon.
    public List<AlignedPromotion> AutoPromotions { get; set; } = [];

    public List<PromotionItemEvaluateResultDto> Items { get; set; } = [];

    public OrderPromotionEvaluateResultDto Order { get; set; } = null!;

    public decimal TotalDiscountAmount { get; set; }

    public decimal DiscountOnShipping { get; set; }

    public bool FreeShipping { get; set; }

    public List<PromotionRewardResultDto>? OrderRewards { get; set; }

    // Voucher/coupon user đã áp dụng; PromotionEngine tự resolve conflict mỗi lần evaluate
    public List<PromotionImplementation> UserAppliedImplementations { get; set; } = [];

    public DateTime CalculatedAt { get; set; }
}