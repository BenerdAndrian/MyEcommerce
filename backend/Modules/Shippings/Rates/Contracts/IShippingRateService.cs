public interface IShippingRateService
{
    Task<ShippingRateResponse> GetRatesForShipment(
        UserAddress userAddress,
        Warehouse warehouse,
        List<ParcelSpecDto> parcelSpecs);

    // Rate cho tuyến tùy ý qua provider kho bật (after-sale: khách → kho, kho → khách)
    Task<ShippingRateResponse> GetRatesForRouteAsync(
        int warehouseId,
        Address from,
        Address to,
        List<ParcelSpecDto> parcelSpecs);

    Task<List<List<FulfillmentShipments>>> GetShippingRatesAsync(
        List<List<FulfillmentShipments>> fulfillmentShipments,
        UserAddress toAddress);
}