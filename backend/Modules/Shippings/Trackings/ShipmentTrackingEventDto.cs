// Một mốc hành trình vận chuyển trả cho màn kho (một kiện giao). Tên trường giống entity cũ (occuredAt) để frontend
// dùng chung kiểu với hành trình của đơn (api/Shipment/ShipmentTrackingEvents/{orderId}).
public class ShipmentTrackingEventDto
{
    public int Id { get; set; }
    public ShipmentStatus Status { get; set; }
    // Mã trạng thái gốc của hãng, vd. "GHN: picking"
    public string? Description { get; set; }
    public DateTime OccuredAt { get; set; }
    public string? TrackingCode { get; set; }

    public static ShipmentTrackingEventDto From(ShipmentTrackingEvent x) => new()
    {
        Id = x.Id,
        Status = x.status,
        Description = x.Description,
        OccuredAt = x.OccuredAt,
        TrackingCode = x.TrackingCode
    };
}
