public interface IShipmentTrackingEventsRepository : IBaseRepository<ShipmentTrackingEvent>
{
    Task<List<ShipmentTrackingEvent>> GetByOrderWarehouseShipmentIdAsync(
        int orderWarehouseShipmentId);

    Task<List<ShipmentTrackingEvent>> GetByOrderIdAsync(int orderId);

    // Dòng hành trình mới nhất của một kiện trong shipment (chống ghi lặp callback); kiện chưa có dòng → dòng cũ không mã
    Task<ShipmentTrackingEvent?> GetLatestAsync(int orderWarehouseShipmentId, string? trackingCode);
}
