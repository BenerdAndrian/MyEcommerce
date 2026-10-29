// Loại sản phẩm (decision 10). Tách khỏi trạng thái hiển thị (Product.IsActive):
// quà tặng vẫn là hàng tồn kho thật, có thể bán/niêm yết hoặc không tùy cấu hình.
public enum ProductType
{
    Regular = 0,
    Gift = 1,
    // s15v F&B (design/food-beverage.md FB2): nguyên liệu — tồn / mua hàng / điều chuyển / giá vốn như hàng thường, không bao giờ bán
    // hay hiện ra ngoài; món làm khi gọi trừ nó theo định lượng
    Ingredient = 2
}

// s15v F&B (FB1 c): cách theo dõi tồn của sản phẩm. Stocked = có tồn riêng (mặc định, như trước); Recipe = làm khi gọi, trừ nguyên liệu
// theo định lượng (module FoodService); None = không theo dõi (vd. nước lọc miễn phí). Luật: ProductStockTrackingRules.
public enum ProductStockTracking
{
    Stocked = 0,
    Recipe = 1,
    None = 2
}
