using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using es;

//1 shipment có thể có 1-N shipmentItem
//1 order có thể có 1-n shipmentIte
[Table("ShipmentItem")]
public class ShipmentItem : Entity
{
    public int ShipmentId{set;get;}
    public EstimatedShipment Shipment{set;get;} =null!;
    public int OrderItemId{set;get;}
    public int WarehouseId{set;get;}
    public virtual OrderItem OrderItem{set;get;} = null!;
    public int Quantity{set;get;}
}