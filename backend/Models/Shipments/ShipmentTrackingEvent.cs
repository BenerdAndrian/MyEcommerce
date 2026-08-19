using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

//như một transaction lưu lại lịch sử 
[Table("ShipmentTrackingEvents")]
public class ShipmentTrackingEvent
{
    [Key]
    public int ShipmentTrackEventId{set;get;}
    public int ShipmentId{set;get;}
    public virtual Shipment Shipment{set;get;} = null!;
    public ShipmentStatus status{set;get;}
    public string? Description{set;get;}
    public DateTime OccuredAt{set;get;}
}