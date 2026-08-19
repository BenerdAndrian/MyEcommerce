using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using es;

//1 shipment có thể có 1-N shipmentItem
//1 order có thể có 1-n shipmentIte
[Table("ShipmentItem")]
public class ShipmentItem
{
    [Key]
    public int ShipmentItemId{set;get;}
    public int ShipmentId{set;get;}
    public Shipment Shipment{set;get;} =null!;
    public int OrderItemId{set;get;}
    public int WarehouseId{set;get;}
    public virtual OrderItem OrderItem{set;get;} = null!;
    public int Quantity{set;get;}
}