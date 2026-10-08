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
}