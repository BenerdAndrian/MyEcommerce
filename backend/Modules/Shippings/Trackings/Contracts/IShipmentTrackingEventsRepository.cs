public interface IShipmentTrackingEventsRepository : IBaseRepository<ShipmentTrackingEvent>
{
    Task<List<ShipmentTrackingEvent>> GetByOrderWarehouseShipmentIdAsync(
        int orderWarehouseShipmentId);

    Task<List<ShipmentTrackingEvent>> GetByOrderIdAsync(int orderId);
}
