using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

//như một transaction lưu lại lịch sử tracking của 1 shipment (OrderWarehouseShipment)
[Table("ShipmentTrackingEvents")]
public class ShipmentTrackingEvent : Entity
{
    public int OrderWarehouseShipmentId { set; get; }
    public virtual OrderWarehouseShipment OrderWarehouseShipment { set; get; } = null!;
    public ShipmentStatus status{set;get;}
    public string? Description{set;get;}
    public DateTime OccuredAt{set;get;}
}
