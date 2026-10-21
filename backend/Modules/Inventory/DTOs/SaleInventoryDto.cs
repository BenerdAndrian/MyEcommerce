using System.ComponentModel.DataAnnotations;

public class SaleInventoryDto
{
    [Range(1, int.MaxValue,
        ErrorMessage = "ProductVariantID phải lớn hơn 0.")]
    public int ProductVariantID { get; set; }

    [Range(1, int.MaxValue,
        ErrorMessage = "WarehouseID phải lớn hơn 0.")]
    public int WarehouseID { get; set; }

    [Range(1, int.MaxValue,
        ErrorMessage = "Số lượng hàng giữ lại phải lớn hơn 0.")]
    public int SaleProductQuantity { get; set; }

    // Đơn của lần xuất bán (P2: giá vốn theo đơn, hàng trả nhập lại đúng giá đã xuất)
    public int? OrderId { get; set; }
}