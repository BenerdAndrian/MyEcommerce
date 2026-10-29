using ef;

// "Còn bán" (s15): variant đang bán VÀ sản phẩm đang bán. Một luật cho giỏ, checkout và đặt hàng.
// Cần Include variant.Product. Quà tặng (ProductType.Gift) cấp phát qua OrderService.Gifts, không đi qua luật này.
// s15v F&B: nguyên liệu không bao giờ bán; món làm khi gọi / không theo dõi tồn chỉ bán tại quầy (đơn online cần phân bổ kho theo
// tồn riêng — F&B bước 1b mở cho món làm khi gọi).
public static class ProductAvailability
{
    public const string NotSellableMessage = "Sản phẩm đã ngừng bán.";

    public static bool IsSellable(ProductVariants variant) =>
        IsActive(variant) && variant.Product.ProductType != ProductType.Ingredient
        && ProductStockTrackingRules.TracksOwnStock(variant.Product);

    // Quầy POS: hàng bán thường (không quà / nguyên liệu); món làm khi gọi được (định lượng kiểm ở quầy)
    public static bool IsSellableAtCounter(ProductVariants variant) =>
        IsActive(variant) && variant.Product.ProductType == ProductType.Regular;

    private static bool IsActive(ProductVariants variant) =>
        variant.IsActive && variant.Product is { IsActive: true };
}
