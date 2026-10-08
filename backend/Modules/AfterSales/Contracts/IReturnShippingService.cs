public interface IReturnShippingService
{
    Task<ShippingRateResponse> GetRatesForReturnShipmentAsync(
        int afterSaleId,
        UserAddress pickupAddress,
        Warehouse warehouse,
        List<ParcelSpecDto> parcelSpecs);
}