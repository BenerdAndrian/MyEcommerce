using es;

public class ShippingCalculationService : IShippingCalculationService
{
    private readonly ShippingProviderFactory _providerFactory;

    public ShippingCalculationService(
        ShippingProviderFactory providerFactory)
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
// tạo một hàm nhận shipmentId và lấy cache ra -> map vô buylabelRequest và gọi hàm buy này
public async Task<LabelBoughtResult> BuyLabelFromCheckoutCacheAsync(
    int shipmentId,
    CancellationToken cancellationToken)
{
       var shipment =
        await _orderWarehouseShipmentRepository.GetByShipmentId(
            shipmentId,
            cancellationToken);

          ValidateCanBuyLabel(shipment);

    var shippingData = await _checkoutCacheService
        .GetShippingDataAsync(shipmentId, cancellationToken);

    ValidateShippingData(shippingData);
    var request = _mapper.Map<BuyLabelRequest>(shippingData);

    return await BuyLabelAsync(request,"Easypost", cancellationToken);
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

public async Task<VoidShippingPurchaseResult> VoidShippingPurchaseAsync(
    int shipmentId,
    CancellationToken cancellationToken = default)
{
    var shipment =
        await _orderWarehouseShipmentRepository.GetByShipmentId(
            shipmentId,
            cancellationToken);

    ValidateCanVoidShippingPurchase(shipment);

    var shippingData =
        await _checkoutCacheService.GetShippingDataAsync(
            shipmentId,
            cancellationToken);

    ValidateShippingData(shippingData);

    var provider =
        _providerFactory.Get(shipment.ShippingCode);

    return await provider.VoidShippingPurchaseAsync(
        shippingData,
        cancellationToken);
}
private void ValidateCanBuyLabel(
    OrderWarehouseShipment shipment)
{
    if (shipment == null)
        throw new NotFoundException(
            "Shipment không tồn tại.");

    if (shipment.Status != OrderWarehouseShipmentStatus.Packed)
        throw new BusinessException(
            "Shipment chưa được packing hoàn tất.");

    if (shipment.Parcels == null || !shipment.Parcels.Any())
        throw new BusinessException(
            "Shipment chưa có parcel.");

    foreach (var parcel in shipment.Parcels)
    {
        if (parcel.Items == null || !parcel.Items.Any())
        {
            throw new BusinessException(
                $"Parcel {parcel.Id} chưa có item.");
        }
    }
}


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
                .SelectMany(x => x.ShippingRates)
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

    private BestWarehouseAllocation FindCheapestAllocation(
        List<List<FulfillmentShipments>> allocations)
    {
        var evaluations = EvaluateAllocations(
            allocations,
            ShippingMethodType.Economy
        );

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

    private BestWarehouseAllocation FindFastestAllocation(
        List<List<FulfillmentShipments>> allocations)
    {
        var evaluations = EvaluateAllocations(
            allocations,
            ShippingMethodType.Fastest
        );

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

        var cheapest = FindCheapestAllocation(allocations);

        var fastest = FindFastestAllocation(allocations);

        return new List<BestWarehouseAllocation>
    {
        cheapest,
        fastest
    };
    }

   public ShippingRateResult? OptimizeEconomicalShipping(
    List<ShippingRateResult> rates)
{
    var rate = rates
        .Where(x => x.Method == ShippingMethodType.NotClassiFied)
        .OrderBy(x => x.Rate)
        .ThenBy(x => x.DeliveryDays)
        .FirstOrDefault();

    if (rate == null)
        return null;

    return new ShippingRateResult
    {
        RateId = rate.RateId,
        Rate = rate.Rate,
        Currency = rate.Currency,
        Carrier = rate.Carrier,
        Service = rate.Service,
        DeliveryDays = rate.DeliveryDays,
        DeliveryDateGuaranteed = rate.DeliveryDateGuaranteed,
        Method = ShippingMethodType.Economy
    };
}


public ShippingRateResult? OptimizeSpeedShipping(
    List<ShippingRateResult> rates)
{
    var fastestRate = rates
        .Where(x => x.Method == ShippingMethodType.NotClassiFied)
        .OrderBy(x => x.DeliveryDays)
        .ThenBy(x => x.Rate)
        .FirstOrDefault();

    if (fastestRate == null)
        return null;

    return new ShippingRateResult
    {
        RateId = fastestRate.RateId,
        Rate = fastestRate.Rate,
        Currency = fastestRate.Currency,
        Carrier = fastestRate.Carrier,
        Service = fastestRate.Service,
        DeliveryDays = fastestRate.DeliveryDays,
        DeliveryDateGuaranteed = fastestRate.DeliveryDateGuaranteed,
        Method = ShippingMethodType.Fastest
    };
}



    public ShippingRateResult? FindSuperFastShipping(
    List<ShippingRateResult> rates,
    UserAddress userAddress,
    WarehouseResponseDto warehouse,
    ShippingMethod method)
{
    var distance = GeoDistanceCalculator.HaversineDistanceKm(
        warehouse.Latitude,
        warehouse.Longitude,
        userAddress.Latitude,
        userAddress.Longitude);

    if (distance > method.MaxDistance)
        return null;

    var superFastRate = rates
        .Where(x => x.Method == ShippingMethodType.NotClassiFied)
        .Where(x => x.DeliveryDays <= method.MaxDeliveryDates)
        .OrderBy(x => x.DeliveryDays)
        .ThenBy(x => x.Rate)
        .FirstOrDefault();

    if (superFastRate == null)
        return null;

    superFastRate.Method = ShippingMethodType.Superfast;

    return superFastRate;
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
    public decimal CalculateHeight(List<ParcelFullfillment> parcels)
    {
        return parcels.Max(x => x.ParcelSpecDto.Length);
    }
}