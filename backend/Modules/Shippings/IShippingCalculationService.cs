public interface IShippingCalculationService
{
        Task<List<ShippingRateResult>> GetShippingRatesAsync(CreateShippingRateDto request,
        string shippingCode);
        List<BestWarehouseAllocation> GetBestAllocation(List<List<FulfillmentShipments>> allocations);
        Task<ShippingRateResult>OptimizeEconomicalShipping(List<List<FulfillmentShipments>> rates);
        Task<ShippingRateResult>OptimizeSpeedShipping(List<List<FulfillmentShipments>> rates);
        decimal CalculateTotalWeight(List<ParcelFullfillment> parcels);
        decimal CalculateTotalHeight(List<ParcelFullfillment> parcels);
        decimal CalculateWidth(List<ParcelFullfillment> parcels);
        decimal CalculateLength(List<ParcelFullfillment> parcels);

        
}