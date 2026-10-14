// Loại sản phẩm (decision 10). Tách khỏi trạng thái hiển thị (Product.IsActive):
// quà tặng vẫn là hàng tồn kho thật, có thể bán/niêm yết hoặc không tùy cấu hình.
public enum ProductType
{
    Regular = 0,
    Gift = 1
}
