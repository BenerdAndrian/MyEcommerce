namespace YourProject.Features.AfterSales.ReturnShipping;

public class ReturnShippingService : IReturnShippingService
{
    private readonly IShippingRateService _shippingRateService;

    public ReturnShippingService(
        IShippingRateService shippingRateService)
    {
        _shippingRateService = shippingRateService;
    }

    public async Task<ShippingRateResponse>
        GetRatesForReturnShipmentAsync(
            int afterSaleId,
            UserAddress pickupAddress,
            Warehouse warehouse,
            List<ParcelSpecDto> parcelSpecs)
    {
        return await _shippingRateService
            .GetRatesForShipment(
                pickupAddress,
                warehouse,
                parcelSpecs);
    }
}