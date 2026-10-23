public class PackingItemDto
{
    public int ProductId { get; set; }

    public int ProductVariantId { get; set; }

    public string Sku { get; set; } = null!;

    public string ProductName { get; set; } = null!;

    public string? ImageUrl { get; set; }

    public List<OptionValueDto> OptionValues { get; set; } = [];

    //giữ price để phục vụ COD, giá này là đã áp dụng mọi promotion(auto/applied) và chia ra theo quantity

    public decimal PromotionUnitPrice { get; set; }


    public int AllocatedQuantity { get; set; }

    public int PackedQuantity { get; set; }

    public int RemainingQuantity { get; set; }

    public string ShippingPreference { get; set; } = null!;

    // s15r: ghi chú của khách cho dòng hàng (thay ItemMessage cũ không ai gán)
    public string? CustomerNote { get; set; }

    public List<PromotionSnapshotDto> AutoPromotions { get; set; } = [];

    public List<PromotionSnapshotDto> UserAppliedPromotions { get; set; } = [];

    public List<GiftSnapshotDto> Gifts { get; set; } = [];
}