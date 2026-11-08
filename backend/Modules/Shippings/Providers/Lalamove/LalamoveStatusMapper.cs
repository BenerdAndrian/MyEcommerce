// Trạng thái đơn Lalamove (ASSIGNING_DRIVER, ON_GOING, PICKED_UP, COMPLETED, CANCELED, REJECTED, EXPIRED) + POD điểm giao → trạng thái nội bộ.
// Dùng chung cho webhook và đối soát định kỳ.
public static class LalamoveStatusMapper
{
    public static ShipmentStatus? Map(LalamoveOrder order)
    {
        // Điểm giao (mọi stop sau điểm lấy) báo thất bại: giao không thành công dù đơn đã/đang hoàn tất
        var dropOffFailed = order.Stops.Skip(1).Any(x => x.Pod?.Status == "FAILED");

        return order.Status switch
        {
            "ASSIGNING_DRIVER" or "ON_GOING" => ShipmentStatus.PickUpScheduled,
            "PICKED_UP" => dropOffFailed ? ShipmentStatus.DeliveryFailed : ShipmentStatus.OutForDelivery,
            "COMPLETED" => dropOffFailed ? ShipmentStatus.DeliveryFailed : ShipmentStatus.Delivered,
            // Hủy do mình đi qua luồng hủy nhãn (không qua tracking). Hãng tự hủy (CS hủy để tạo lại đơn), hết hạn không có
            // tài xế, hai tài xế từ chối: không đổi kiện, ghi hành trình + báo Admin / kho đặt lại (cancel-and-clone đi kèm ORDER_REPLACED)
            "CANCELED" or "CANCELLED" or "EXPIRED" or "REJECTED" => ShipmentStatus.Exception,
            _ => null
        };
    }

    public static CarrierTrackingUpdate ToUpdate(string orderId, LalamoveOrder order, ShipmentStatus status, DateTime? occurredAt) => new()
    {
        TrackingCode = orderId,
        Status = status,
        Description = $"Lalamove: {order.Status}",
        OccurredAt = (occurredAt ?? DateTime.UtcNow).ToUniversalTime()
    };
}
