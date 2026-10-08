public class ParcelItemDto
{
    public int ProductId { get; set; }

    public int ProductVariantId { get; set; }

    public string Sku { get; set; } = null!;

    public string ProductName { get; set; } = null!;

    public string? ImageUrl { get; set; }

    public string? ShortDescription { get; set; }

    public List<ProductOptionValueDto> OptionValues { get; set; } = [];

    public decimal UnitPrice { get; set; }

    public int Quantity { get; set; }

    public string ShippingPreference { get; set; } = null!;

    public string? ItemMessage { get; set; }

    public decimal? CheckoutShippingRate { get; set; }

    public List<PromotionSnapshotDto> AutoPromotions { get; set; } = [];

    public List<PromotionSnapshotDto> UserAppliedPromotions { get; set; } = [];

    public List<GiftSnapshotDto> Gifts { get; set; } = [];
}