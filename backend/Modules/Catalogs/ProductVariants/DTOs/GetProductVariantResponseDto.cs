//lấy thông tin chung chung của productVariant (vd: lấy danh sách các productVariant của một productId)
public class GetProductVariantResponseDto
{
    public int ProductVariantID { get; set; }

    public int ProductID { get; set; }

    public string SKU { get; set; } = null!;

    public string? Barcode { get; set; }

    public decimal Price { get; set; }

    public int SoldQuantity{set;get;}

    // Admin thấy cả phiên bản ngừng bán (false); khách chỉ nhận phiên bản đang bán
    public bool IsActive { get; set; }

    public List<int> OptionValues { get; set; } = new();

    // Mua online được theo cách nào (VariantPurchaseAvailability): còn hàng ở kho giao hàng / ở cửa hàng nhận đơn.
    // OnStock = một trong hai; trang sản phẩm khóa nút mua khi false (trước đây chỉ biết khi vào trang thanh toán)
    public bool OnStock { get; set; }
    public bool DeliveryAvailable { get; set; }
    public bool PickupAvailable { get; set; }
}
