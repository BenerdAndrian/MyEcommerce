public interface IShippingRateService
{
    Task<ShippingRateResponse> GetRatesForShipment(
        UserAddress userAddress,
        Warehouse warehouse,
        List<ParcelSpecDto> parcelSpecs);

    Task<List<List<FulfillmentShipments>>> GetShippingRatesAsync(
        List<List<FulfillmentShipments>> fulfillmentShipments,
        UserAddress toAddress);
}