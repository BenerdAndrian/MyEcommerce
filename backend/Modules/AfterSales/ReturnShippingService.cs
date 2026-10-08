namespace YourProject.Features.AfterSales.ReturnShipping;

public class ReturnShippingService : IReturnShippingService
{
    private readonly IShippingService _shippingService;

    public ReturnShippingService(
        IShippingService shippingService)
    {
        _shippingService = shippingService;
    }

    public async Task<ShippingRateResponse>
        GetRatesForReturnShipmentAsync(
            int afterSaleId,
            UserAddress pickupAddress,
            Warehouse warehouse,
            List<ParcelSpecDto> parcelSpecs)
    {
        return await _shippingService
            .GetRatesForShipment(
                pickupAddress,
                warehouse,
                parcelSpecs);
    }
}