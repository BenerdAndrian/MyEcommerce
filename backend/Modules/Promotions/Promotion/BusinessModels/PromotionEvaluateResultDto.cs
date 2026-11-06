using es;

public class PromotionEvaluationResultDto
{
    public List<PromotionItemEvaluateResultDto> Items { get; set; } = [];
    public OrderPromotionEvaluateResultDto Order { get; set; } = null!;
    public decimal TotalDiscountAmount { get; set; }
    public decimal DiscountOnShipping{set;get;}
    public bool FreeShipping{set;get;}
    public List<PromotionRewardResultDto>? OrderRewards{set;get;}
}

public class PromotionItemEvaluateResultDto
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
    public ShippingPromotion? ShippingPromotion{set;get;}
    public RewardResultDto? Gift { get; set; }
}

public class RewardResultDto
{
    public int ProductId { get; set; }

    public int ProductVariantId { get; set; }

    public string? PrimaryImageUrl{set;get;}

    public int Quantity { get; set; }

    // Hiển thị quà (điền khi engine chọn phiên bản, GiftVariantCatalog)
    public string? ProductName { get; set; }
    public string? VariantLabel { get; set; }
    // Được đổi sang phiên bản khác của cùng sản phẩm khi phiên bản ưu tiên hết hàng (GiftMode khác FixedVariant)
    public bool AllowSubstitute { get; set; }
}