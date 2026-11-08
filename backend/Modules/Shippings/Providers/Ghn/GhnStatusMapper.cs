// Trạng thái GHN (tài liệu "Order Status Codes") → trạng thái carrier nội bộ
public static class GhnStatusMapper
{
    // Cùng một cách ghi nhận cho webhook và đối soát định kỳ (TrackingReconcileService)
    public static CarrierTrackingUpdate ToUpdate(string orderCode, string ghnStatus, ShipmentStatus status, DateTime? occurredAt) => new()
    {
        TrackingCode = orderCode,
        Status = status,
        Description = $"GHN: {ghnStatus}",
        OccurredAt = (occurredAt ?? DateTime.UtcNow).ToUniversalTime()
    };

    public static ShipmentStatus? Map(string status) => status switch
    {
        "ready_to_pick" or "picking" or "money_collect_picking" => ShipmentStatus.PickUpScheduled,
        "picked" or "storing" or "sorting" or "transporting" => ShipmentStatus.InTransit,
        "delivering" or "money_collect_delivering" => ShipmentStatus.OutForDelivery,
        "delivered" => ShipmentStatus.Delivered,
        // Giao thất bại và đang hoàn về người gửi: chưa về tới kho
        "delivery_fail" or "waiting_to_return" or "return" or "return_transporting"
            or "return_sorting" or "returning" or "return_fail" => ShipmentStatus.DeliveryFailed,
        "returned" => ShipmentStatus.Returned,
        "cancel" => ShipmentStatus.Cancelled,
        // Sự cố cần người xử lý: không đổi parcel, ghi hành trình + báo Admin / kho (ShipmentTrackingService)
        "exception" or "lost" or "damage" or "scrap" => ShipmentStatus.Exception,
        _ => null
    };

    public static bool NeedsManualHandling(string status) =>
        status is "exception" or "lost" or "damage" or "scrap";
}
