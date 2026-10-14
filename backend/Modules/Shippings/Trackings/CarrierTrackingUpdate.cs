// Cập nhật tracking đã chuẩn hóa từ carrier (webhook EasyPost, ...)
public class CarrierTrackingUpdate
{
    public string TrackingCode { get; set; } = null!;

    public ShipmentStatus Status { get; set; }

    public string? Description { get; set; }

    public DateTime OccurredAt { get; set; }
}
