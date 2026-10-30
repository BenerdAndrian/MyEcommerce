// Tồn kho ban đầu khi tạo variant (s15d): mỗi kho một dòng; không gửi / số lượng 0 = chưa có hàng ở kho đó
public class InitialStockDto
{
    public int WarehouseId { get; set; }

    public int Quantity { get; set; }

    // Giá vốn tồn đầu (tùy chọn, P2); không gửi = chưa có giá vốn
    public decimal? UnitCost { get; set; }
    // F&B 3a: hạn sử dụng của lô (bắt buộc với sản phẩm theo hạn khi bật lô; không dùng lô thì bỏ qua)
    public DateTime? ExpiresAt { get; set; }
}
