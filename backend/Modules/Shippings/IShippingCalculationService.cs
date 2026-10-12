using es;

public interface IShippingCalculationService
{
       void FindSuperFastShipping(List<List<FulfillmentShipments>> rates,UserAddress userAddress,ShippingMethod method);
        Task<ShippingRateResponse> GetShippingRatesAsync(CreateShippingRateDto request,
        string shippingCode);
        //kết quả trả ra là tổ hợp warehouse ứng với economical và fastest
        List<BestWarehouseAllocation> GetBestAllocation(List<List<FulfillmentShipments>> allocations);
        Task<ShippingRateResultClassified>OptimizeEconomicalShipping(List<ShippingRateResultClassified> rates);
        Task<ShippingRateResultClassified>OptimizeSpeedShipping(List<ShippingRateResultClassified> rates);
        decimal CalculateTotalWeight(List<ParcelFullfillment> parcels);
        decimal CalculateTotalHeight(List<ParcelFullfillment> parcels);
        decimal CalculateWidth(List<ParcelFullfillment> parcels);
        decimal CalculateLength(List<ParcelFullfillment> parcels);
        
        Task<LabelBoughtResult> BuyLabelAsync(
        BuyLabelRequest request,
        string provider,
    CancellationToken cancellationToken);

   
        
}