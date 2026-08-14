using System.ComponentModel.DataAnnotations.Schema;

//như một transaction lưu lại lịch sử 
[Table("ShipmentTrackingEvents")]
public class ShipmentTrackingEvent
{
    public int ShipmentTrackEventId{set;get;}
    public int ShipmentId{set;get;}
    public ShipmentStatus status{set;get;}
    public string? Description{set;get;}
    public DateTime OccuredAt{set;get;}
}