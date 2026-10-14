using es;

public interface IShippingCalculationService
{
        ShippingRateResultClassified? FindSuperFastShipping(List<ShippingRateResultClassified> rates, UserAddress userAddress, double? warehouseLatitude, double? warehouseLongitude, ShippingMethod method);
        Task<ShippingRateResponse> GetShippingRatesAsync(CreateShippingRateDto request,
        string shippingCode);
        //kết quả trả ra là tổ hợp warehouse ứng với economical và fastest
        List<BestWarehouseAllocation> GetBestAllocation(List<List<FulfillmentShipments>> allocations);
        ShippingRateResultClassified? OptimizeEconomicalShipping(List<ShippingRateResultClassified> rates);
        ShippingRateResultClassified? OptimizeSpeedShipping(List<ShippingRateResultClassified> rates);
        decimal CalculateTotalWeight(List<ParcelFullfillment> parcels);
        decimal CalculateTotalHeight(List<ParcelFullfillment> parcels);
        decimal CalculateWidth(List<ParcelFullfillment> parcels);
        decimal CalculateLength(List<ParcelFullfillment> parcels);
        
        Task<LabelBoughtResult> BuyLabelAsync(
        BuyLabelRequest request,
        string provider,
    CancellationToken cancellationToken);

    // Đối soát mua label (chỉ đọc ở provider)
    Task<LabelBoughtResult> LookupPurchasedLabelsAsync(
        BuyLabelRequest request,
        string provider,
        CancellationToken cancellationToken);

   
        
}