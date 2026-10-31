public class StockResponseDto
{
    public int StockID{set;get;}
    public int ProductVariantID{set;get;}
    public string ProductVariantName{set;get;} =null!;
    public int WarehouseID{set;get;}
    public string WarehouseName{set;get;} = null!;
    public int OnHand{set;get;}
    public int ReservedQuantity{set;get;}

    public int Available  => OnHand - ReservedQuantity;
    // Hàng theo lô: lượng đã hết hạn còn tồn (chỉ hủy được / quản lý đổi hạn có lý do) và phần còn trống dùng được (bỏ hết hạn)
    public int Expired { get; set; }
    public int UsableAvailable { get; set; }
}