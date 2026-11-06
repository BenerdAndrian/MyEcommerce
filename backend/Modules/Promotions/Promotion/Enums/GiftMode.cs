// Quà tặng là phiên bản nào (user 2026-11-05):
// FixedVariant = đúng phiên bản admin chọn; AnyVariantOfProduct = admin chọn sản phẩm, phiên bản nào còn hàng cũng được;
// SamePurchasedVariant = đúng phiên bản khách mua (hết hàng → phiên bản khác của cùng sản phẩm, không còn → không tặng).
// Lưu dạng int, chỉ thêm cuối.
public enum GiftMode
{
    FixedVariant = 0,
    AnyVariantOfProduct = 1,
    SamePurchasedVariant = 2
}
