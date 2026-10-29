using ef;

// s15v F&B (design/food-beverage.md FB1, FB2): luật thuần của cách theo dõi tồn. Một chỗ cho "sản phẩm này có dòng tồn riêng không".
public static class ProductStockTrackingRules
{
    public const string NoOwnStockMessage = "Sản phẩm không có tồn riêng (làm khi gọi / không theo dõi): nhập nguyên liệu thay vì nhập món.";
    public const string HasStockMessage = "Sản phẩm còn tồn kho: đưa tồn về 0 (bán / điều chỉnh) trước khi đổi sang làm khi gọi / không theo dõi.";

    public static bool TracksOwnStock(ProductStockTracking tracking) => tracking == ProductStockTracking.Stocked;

    public static bool TracksOwnStock(Product product) => TracksOwnStock(product.StockTracking);

    // null = hợp lệ. Nguyên liệu / quà luôn có tồn thật; chỉ hàng bán (Regular) mới làm khi gọi / không theo dõi.
    public static string? Validate(ProductType type, ProductStockTracking tracking)
    {
        if (!Enum.IsDefined(tracking))
            return "Cách theo dõi tồn không hợp lệ.";
        if (!Enum.IsDefined(type))
            return "Loại sản phẩm không hợp lệ.";
        if (type != ProductType.Regular && tracking != ProductStockTracking.Stocked)
            return "Nguyên liệu và quà tặng phải có tồn kho riêng.";
        return null;
    }
}
