// Cập nhật tracking đã chuẩn hóa từ carrier (webhook EasyPost, ...)
public class CarrierTrackingUpdate
{
    public string TrackingCode { get; set; } = null!;

    public ShipmentStatus Status { get; set; }

    public string? Description { get; set; }

    public DateTime OccurredAt { get; set; }

    // Giờ dùng cho mốc nghiệp vụ (Delivered, hạn đổi/trả): giờ hãng, không vượt quá bây giờ (đồng hồ hãng lệch / dữ liệu sai)
    public DateTime EffectiveAt(DateTime utcNow) => OccurredAt <= utcNow ? OccurredAt : utcNow;
}
