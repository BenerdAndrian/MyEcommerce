using System.ComponentModel.DataAnnotations.Schema;

[Table("ParcelItems")]
public class ParcelItem : Entity
{
    public int OrderItemId { get; set; }

    public int ProductVariantId { get; set; }
    public ProductVariants ProductVariant { get; set; } = null!;
     public int OrderWarehouseItemId { get; set; }
    public OrderWarehouseItem OrderWarehouseItem { get; set; } = null!;
    
    public int Quantity { get; set; }

    // P4: số đơn vị đã quét xác nhận đúng hàng. Đọc qua PackingScanRules.Effective (sau khi sửa / tách / gộp kiện,
    // số quét lớn hơn số trong kiện được kẹp lại; phần chuyển sang kiện khác phải quét lại)
    public int ScannedQuantity { get; set; }
}