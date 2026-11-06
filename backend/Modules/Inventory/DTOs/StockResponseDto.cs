public class StockResponseDto
{
    public int StockID{set;get;}
    public int ProductVariantID{set;get;}
    // SKU của phiên bản
    public string ProductVariantName{set;get;} =null!;
    // Tên sản phẩm (rỗng khi truy vấn không nạp sản phẩm)
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    // Tên phiên bản theo giá trị tùy chọn, vd. "Hải sản · Cấp 1" (VariantLabelRules); null = sản phẩm một phiên bản
    public string? VariantLabel { get; set; }
    public int WarehouseID{set;get;}
    public string WarehouseName{set;get;} = null!;
    public int OnHand{set;get;}
    public int ReservedQuantity{set;get;}

    public int Available  => OnHand - ReservedQuantity;
    // Hàng theo lô: lượng đã hết hạn còn tồn (chỉ hủy được / quản lý đổi hạn có lý do) và phần còn trống dùng được (bỏ hết hạn)
    public int Expired { get; set; }
    public int UsableAvailable { get; set; }
}