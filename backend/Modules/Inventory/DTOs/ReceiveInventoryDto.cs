using System.ComponentModel.DataAnnotations;

public class ReceiveInventoryDto
{
    [Range(1, int.MaxValue,
        ErrorMessage = "ProductVariantID phải lớn hơn 0.")]
    public int ProductVariantID { get; set; }

    [Range(1, int.MaxValue,
        ErrorMessage = "WarehouseID phải lớn hơn 0.")]
    public int WarehouseID { get; set; }

    [Range(1, int.MaxValue,
        ErrorMessage = "Số lượng hàng nhận vào phải lớn hơn 0.")]
    public int ReceivedProductQuantity { get; set; }

    // s15e P1: nguồn hàng (PO, tồn đầu kỳ, hàng có sẵn, được tặng…); mặc định Unspecified như trước
    public InventorySourceType SourceType { get; set; }

    // Ghi chú thay cho lý do mặc định ("Hàng được nhập về"); bắt buộc khi SourceType = Other
    [StringLength(255)]
    public string? Note { get; set; }

    // Do module Procurement gán khi nhập theo phiếu nhập của PO
    public int? GoodsReceiptLineId { get; set; }
    // F&B 3a: hạn sử dụng của lô nhập (bắt buộc khi bật theo lô và sản phẩm theo hạn; bỏ qua khi không dùng lô)
    public DateTime? ExpiresAt { get; set; }

    // s15v F&B 1e-2: do phiếu mua nhanh gán (nguồn QuickPurchase); nhập tay luôn bị xóa
    public int? QuickPurchaseLineId { get; set; }

    // P2: giá nhập 1 đơn vị (không gồm VAT). Có → tính lại giá vốn bình quân; không có → giữ bình quân hiện tại.
    // Hàng có sẵn / được tặng: 0 hoặc giá ước tính do admin nhập.
    [Range(typeof(decimal), "0", "9999999999999999.9999", ErrorMessage = "Giá nhập không được âm.")]
    public decimal? UnitCost { get; set; }
}
