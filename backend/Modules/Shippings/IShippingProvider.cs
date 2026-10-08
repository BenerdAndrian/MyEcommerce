public interface IShippingProvider
{
    public string ShippingCode{get;}
    Task<ShippingRateResponse> GetShippingRatesAsync(
    CreateShippingRateDto request);
    Task<ShippingRateResponse> GetMultiParcelShippingRatesAsync(
    CreateShippingRateDto request);
    Task<VoidShippingPurchaseResult> VoidShippingPurchaseAsync(
        OrderWarehouseShipment shipment,
        CancellationToken cancellationToken = default);
}