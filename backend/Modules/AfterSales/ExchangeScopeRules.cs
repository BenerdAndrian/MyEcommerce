// Phạm vi hàng được đổi sang (user 2026-11-01): shop chọn qua BusinessSettings `AfterSales.ExchangeScope`.
// Giá trị lưu là int (BusinessSettings chỉ lưu số) → map sang enum ở đây, một chỗ.
public enum ExchangeScope
{
    // Chỉ phân loại khác (màu, size…) của cùng sản phẩm
    SameProduct = 0,
    // Sản phẩm bất kỳ cùng danh mục
    SameCategory = 1,
    // Sản phẩm bất kỳ (mặc định, hành vi trước khi có cài đặt)
    AnyProduct = 2
}

public static class ExchangeScopeRules
{
    public static ExchangeScope FromSetting(int value) =>
        Enum.IsDefined(typeof(ExchangeScope), value) ? (ExchangeScope)value : ExchangeScope.SameProduct;   // giá trị lạ → hẹp nhất

    // (sản phẩm, danh mục) của hàng trả và hàng đổi → có được đổi không
    public static bool Allows(ExchangeScope scope, int fromProductId, int fromCategoryId, int toProductId, int toCategoryId) =>
        scope switch
        {
            ExchangeScope.AnyProduct => true,
            ExchangeScope.SameCategory => fromCategoryId == toCategoryId,
            _ => fromProductId == toProductId
        };

    public static string RefusedMessage(ExchangeScope scope) => scope switch
    {
        ExchangeScope.SameCategory => "Shop chỉ nhận đổi sang sản phẩm cùng danh mục.",
        _ => "Shop chỉ nhận đổi sang phân loại khác của cùng sản phẩm."
    };
}
