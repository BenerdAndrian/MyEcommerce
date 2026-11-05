// Hành trình của hãng (user 2026-10-31): mọi trạng thái hãng báo được giữ lại cho khách / kho xem và để đối chứng,
// nhưng chỉ các trạng thái nghiệp vụ (ParcelStatus) mới đổi kiện / tồn kho / đơn. Ba loại dòng chỉ-hành-trình:
//   - hãng đang tới lấy (PickUpScheduled) khi kiện còn chờ lấy,
//   - chặng con cùng trạng thái kiện (storing / sorting / transporting sau picked),
//   - sự cố (Exception: mất / hỏng / ngoại lệ) ở bất kỳ lúc nào → báo Admin + kho.
public static class CarrierTimelineRules
{
    public static bool ShouldRecord(ParcelStatus parcel, ShipmentStatus carrier, ParcelStatus? mapped) =>
        carrier == ShipmentStatus.Exception
        || (carrier == ShipmentStatus.PickUpScheduled && parcel == ParcelStatus.LabelPurchased)
        || mapped == parcel;

    // Callback lặp (GHN gửi lại, đối soát đọc lại) hoặc cùng chặng báo lại: không thêm dòng
    public static bool IsRepeat(ShipmentTrackingEvent? latest, ShipmentStatus status, string? description) =>
        latest != null && latest.status == status && latest.Description == description;

    // Dòng sự cố chỉ nhân viên (Admin / kho) xem: shop xác minh với hãng rồi tự báo khách (gửi lại / hoàn tiền)
    public static bool VisibleToCustomer(ShipmentTrackingEvent e) => e.status != ShipmentStatus.Exception;
}

// Hãng báo sự cố với một kiện của đơn (một lần cho mỗi dòng hành trình mới)
// 2026-11-05: có một dòng hành trình hãng mới cho kiện giao (kể cả chặng không đổi trạng thái) → màn kho tải lại (WarehouseRealtimeHints)
public sealed record ShipmentTrackingRecorded(int OrderId, int ShipmentId, int WarehouseId) : DomainEvent;

public sealed record CarrierExceptionReported(int OrderId, int ShipmentId, int WarehouseId, string TrackingCode, string? Description) : DomainEvent;

// Label đã mua quá N giờ mà hãng chưa lấy hàng (một lần cho mỗi lần mua label)
public sealed record ShipmentPickupDelayed(int OrderId, int ShipmentId, int WarehouseId, string? TrackingCode, DateTime LabelPurchasedAt, int Hours) : DomainEvent;
