public class CheckoutItemCache
{
    public int CategoryId{set;get;}
    public int ProductId{set;get;}
    public int ProductVariantId { set; get; }
    public string ProductName { set; get; } = null!;
    public List<OptionValueDto> OptionValues { set; get; } = new();
    public int Quantity { set; get; }
    public string PrimaryProductImage { set; get; } = null!;
    public decimal UnitPrice { set; get; }
    public decimal SubTotal  => Quantity * UnitPrice;
    public List<PromotionResponseDto>? Promotions{set;get;}
    public decimal? DiscountAmount  { set; get; }
    public decimal? PromotionTotalUnitPrice { set; get; }
    public List<GiftedItem>? CheckoutItemGifted { set; get; }
}