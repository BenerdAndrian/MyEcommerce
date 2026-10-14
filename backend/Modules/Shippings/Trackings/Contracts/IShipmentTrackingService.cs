public interface IShipmentTrackingService
{
    // Tracking events của 1 shipment (OrderWarehouseShipment)
    Task<List<ShipmentTrackingEvent>>
        GetAllShippingTrackingEventsAsync(
            int shipmentId);

    // Tracking events của mọi shipment thuộc 1 order.
    // Customer chỉ xem được order của chính mình.
    Task<List<ShipmentTrackingEvent>>
        GetOrderTrackingEventsAsync(
            int orderId);

    // Áp cập nhật tracking của carrier lên parcel -> shipment -> warehouse -> order.
    // Trả false nếu không tìm thấy parcel theo mã tracking hoặc cập nhật bị bỏ qua.
    Task<bool> ApplyCarrierTrackingUpdateAsync(
        CarrierTrackingUpdate update,
        CancellationToken cancellationToken);
}
