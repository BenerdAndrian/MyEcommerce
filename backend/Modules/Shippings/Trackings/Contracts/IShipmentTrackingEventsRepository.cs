public interface IShipmentTrackingEventsRepository : IBaseRepository<ShipmentTrackingEvent>
{
    Task<List<ShipmentTrackingEvent>> GetByOrderWarehouseShipmentIdAsync(
        int orderWarehouseShipmentId);

    Task<List<ShipmentTrackingEvent>> GetByOrderIdAsync(int orderId);

    // Dòng hành trình mới nhất của shipment (chống ghi lặp callback)
    Task<ShipmentTrackingEvent?> GetLatestAsync(int orderWarehouseShipmentId);
}
