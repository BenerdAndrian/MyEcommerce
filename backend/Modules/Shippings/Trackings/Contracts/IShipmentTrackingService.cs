public interface IShipmentTrackingService
{
    Task<List<ShipmentTrackingEvent>>
        GetAllShippingTrackingEventsAsync(
            int shipmentId);
}