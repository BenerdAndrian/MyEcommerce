using es;

public interface IShippingService
{
    Task<List<List<FulfillmentShipments>>> GetShippingRatesAsync(List<List<FulfillmentShipments>> fullfillPackage, UserAddress ToAddress);
    // Task SelectShippingMethod(int methodId);
    Task<List<ShippingMethodResponseDto>> GetAllShippingMethods() ;
    // Task UpdateOrderShipment(int ShipmentId) ;
    Task<List<Shipment>> GetOrderShipmentsAsync(int orderId);
    
    Task UpdateShippingMethodActive(int shippingMethodId);
    Task UpdateShippingMethodDeActive(int shippingMethodId);
    Task UpdateShippingProviderActive(int shippingProviderId);
    Task UpdateShippingProviderDeActive(int shippingProviderId);
    Task<List<ShipmentProviderResponseDto>> GetAllShippingProviders();
  
    Task <List<ShipmentTrackingEvent>> GetAllShippingTrackingEvents(int shipmentId);
    // Task GetShipmentDetailByShipmentId(int shipmentId);
    
}