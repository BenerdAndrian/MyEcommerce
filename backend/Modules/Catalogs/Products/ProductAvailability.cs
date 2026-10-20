using ef;

// "Còn bán" (s15): variant đang bán VÀ sản phẩm đang bán. Một luật cho giỏ, checkout và đặt hàng.
// Cần Include variant.Product. Quà tặng (ProductType.Gift) cấp phát qua OrderService.Gifts, không đi qua luật này.
public static class ProductAvailability
{
    public const string NotSellableMessage = "Sản phẩm đã ngừng bán.";

    public static bool IsSellable(ProductVariants variant) =>
        variant.IsActive && variant.Product is { IsActive: true };
}
