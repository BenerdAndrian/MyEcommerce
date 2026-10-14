using es;

public class ShippingCalculationService : IShippingCalculationService
{
    private readonly IShippingProviderFactory _providerFactory;

    public ShippingCalculationService(
        IShippingProviderFactory providerFactory)
    {
        _providerFactory = providerFactory;
    }

  public async Task<ShippingRateResponse> GetShippingRatesAsync(
    CreateShippingRateDto request,
    string shippingCode)
{
    var provider =
        _providerFactory.Get(shippingCode);

    if (request.ParcelSpec.Count == 1)
        return await provider.GetShippingRatesAsync(request);

    return await provider.GetMultiParcelShippingRatesAsync(request);
}
//buy
public async Task<LabelBoughtResult> BuyLabelAsync(
    BuyLabelRequest request,
    string shippingCode,
    CancellationToken cancellationToken)
{
    var provider =
        _providerFactory.Get(shippingCode);

    if (request.Parcels.Count == 1)
    {
        return await provider.BuyLabelAsync(
            request,
            cancellationToken);
    }

    return await provider.BuyMultiParcelLabelAsync(
        request,
        cancellationToken);
}

public Task<LabelBoughtResult> LookupPurchasedLabelsAsync(
    BuyLabelRequest request,
    string shippingCode,
    CancellationToken cancellationToken) =>
    _providerFactory.Get(shippingCode)
        .LookupPurchasedLabelsAsync(request, cancellationToken);


    //Hàm này tính tổng tiền ship, ngày giao muộn nhất và số shipment của từng tổ hợp warehouse
    private List<WarehouseAllocationEvaluation> EvaluateAllocations(
     List<List<FulfillmentShipments>> allocations,
     ShippingMethodType shippingMethod)
    {
        var result = new List<WarehouseAllocationEvaluation>();

        foreach (var allocationGroup in allocations)
        {
            var rates = allocationGroup
                .SelectMany(x => x.FulfillmentParcels)
                .SelectMany(x => x.ShippingReponse.Rates)
                .Where(x => x.Method == shippingMethod)
                .ToList();

            // Allocation này không có đủ rate cho shipping method
            if (rates.Count != allocationGroup.Sum(x => x.FulfillmentParcels.Count))
                continue;

            var totalShippingCost = rates.Sum(x => x.Rate);

            var maxDeliveryDays = rates.Max(x => x.DeliveryDays);

            var shipmentCount = allocationGroup.Sum(
                allocation => allocation.FulfillmentParcels.Count
            );

            result.Add(new WarehouseAllocationEvaluation
            {
                FulfillmentShipments = allocationGroup,
                TotalShippingCost = totalShippingCost,
                MaxDeliveryDays = maxDeliveryDays,
                ShipmentCount = shipmentCount
            });
        }

        return result;
    }

    private BestWarehouseAllocation? FindCheapestAllocation(
        List<List<FulfillmentShipments>> allocations)
    {
        var evaluations = EvaluateAllocations(
            allocations,
            ShippingMethodType.Economy
        );

        if (evaluations.Count == 0)
            return null;

        var best = evaluations
            .OrderBy(x => x.TotalShippingCost)
            .ThenBy(x => x.ShipmentCount)
            .ThenBy(x => x.MaxDeliveryDays)
            .First();

        return new BestWarehouseAllocation
        {
            OptimizeType = ShippingOptimizationType.Economical,
            FulfillmentShipments = best.FulfillmentShipments
        };
    }

    private BestWarehouseAllocation? FindFastestAllocation(
        List<List<FulfillmentShipments>> allocations)
    {
        var evaluations = EvaluateAllocations(
            allocations,
            ShippingMethodType.Fastest
        );

        if (evaluations.Count == 0)
            return null;

        var best = evaluations
            .OrderBy(x => x.MaxDeliveryDays)
            .ThenBy(x => x.TotalShippingCost)
            .ThenBy(x => x.ShipmentCount)
            .First();

        return new BestWarehouseAllocation
        {
            OptimizeType = ShippingOptimizationType.Fastest,
            FulfillmentShipments = best.FulfillmentShipments
        };
    }

    public List<BestWarehouseAllocation> GetBestAllocation(
        List<List<FulfillmentShipments>> allocations)
    {

        var result = new List<BestWarehouseAllocation>();

        var cheapest = FindCheapestAllocation(allocations);
        if (cheapest != null)
            result.Add(cheapest);

        var fastest = FindFastestAllocation(allocations);
        if (fastest != null)
            result.Add(fastest);

        return result;
    }

   public ShippingRateResultClassified? OptimizeEconomicalShipping(
    List<ShippingRateResultClassified> rates)
{
    var rate = rates
        .Where(x => x.Method == ShippingMethodType.NotClassiFied)
        .OrderBy(x => x.Rate)
        .ThenBy(x => x.DeliveryDays)
        .FirstOrDefault();

    if (rate == null)
        return null;

    return rate.CloneAs(ShippingMethodType.Economy);
}


public ShippingRateResultClassified? OptimizeSpeedShipping(
    List<ShippingRateResultClassified> rates)
{
    var fastestRate = rates
        .Where(x => x.Method == ShippingMethodType.NotClassiFied)
        .OrderBy(x => x.DeliveryDays)
        .ThenBy(x => x.Rate)
        .FirstOrDefault();

    if (fastestRate == null)
        return null;

    return fastestRate.CloneAs(ShippingMethodType.Fastest);
}



    public ShippingRateResultClassified? FindSuperFastShipping(
    List<ShippingRateResultClassified> rates,
    UserAddress userAddress,
    double? warehouseLatitude,
    double? warehouseLongitude,
    ShippingMethod method)
{
    var distance = GeoDistanceCalculator.HaversineDistanceKm(
        warehouseLatitude,
        warehouseLongitude,
        userAddress.Latitude,
        userAddress.Longitude);

    // Không xác định được khoảng cách → không đảm bảo được hỏa tốc
    if (distance == null)
        return null;

    if (method.MaxDistance.HasValue && distance > method.MaxDistance.Value)
        return null;

    var superFastRate = rates
        .Where(x => x.Method == ShippingMethodType.NotClassiFied)
        .Where(x => x.DeliveryDays <= method.MaxDeliveryDates)
        .OrderBy(x => x.DeliveryDays)
        .ThenBy(x => x.Rate)
        .FirstOrDefault();

    if (superFastRate == null)
        return null;

    // Trả bản sao: rate gốc (NotClassiFied) vẫn giữ nguyên trong danh sách
    return superFastRate.CloneAs(ShippingMethodType.Superfast);
}


    public decimal CalculateTotalWeight(List<ParcelFullfillment> parcels)
    {
        return parcels.Sum(x => x.ParcelSpecDto.TotalWeight);
    }
    public decimal CalculateTotalHeight(List<ParcelFullfillment> parcels)
    {
        return parcels.Sum(x => x.ParcelSpecDto.Height);
    }
    public decimal CalculateWidth(List<ParcelFullfillment> parcels)
    {
        return parcels.Max(x => x.ParcelSpecDto.Width);
    }
    public decimal CalculateLength(List<ParcelFullfillment> parcels)
    {
        return parcels.Max(x => x.ParcelSpecDto.Length);
    }
}