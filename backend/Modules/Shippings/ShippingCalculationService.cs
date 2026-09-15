public class ShippingCalculationService
{
    private readonly ShippingProviderFactory _providerFactory;

    public ShippingCalculationService(
        ShippingProviderFactory providerFactory)
    {
        _providerFactory = providerFactory;
    }

    public async Task<List<ShippingRateResult>> GetShippingRatesAsync(
        CreateShippingRateDto request,
        string shippingCode)
    {
        var provider =
            _providerFactory.Get(shippingCode);
        
        if(request.ParcelSpec.Count ==1) return await provider.GetShippingRatesAsync(request);
        return await provider.GetMultiParcelShippingRatesAsync(request);

        
    }

    private List<WarehouseAllocationEvaluation> EvaluateAllocations(
    List<List<FulfillmentShipments>> allocations)
{
    var result = new List<WarehouseAllocationEvaluation>();

    foreach (var allocationGroup in allocations)
    {
        var totalShippingCost = allocationGroup.Sum(
            allocation => allocation.FulfillmentParcels.Sum(
                parcel => parcel.ShippingRates
                    .First(rate => rate.Method == ShippingMethodType.Economy)
                    .Rate
            )
        );

        var maxDeliveryDate = allocationGroup
            .SelectMany(x => x.FulfillmentParcels)
            .SelectMany(x => x.ShippingRates)
            .Where(x => x.Method == ShippingMethodType.Economy)
            .Max(x => x.DeliveryDateGuaranteed);

        result.Add(new WarehouseAllocationEvaluation
        {
            FulfillmentShipments = allocationGroup,
            TotalShippingCost = totalShippingCost,
            MaxDeliveryDate = maxDeliveryDate,
            ShipmentCount = allocationGroup.Sum(allocation=>allocation.FulfillmentParcels.Count)
        });
    }

    return result;
}

private BestWarehouseAllocation FindCheapestAllocation(
    List<WarehouseAllocationEvaluation> evaluations)
{
    var best = evaluations
        .OrderBy(x => x.TotalShippingCost)
        .ThenBy(x => x.ShipmentCount)
        .ThenBy(x => x.MaxDeliveryDate)
        .First();

    return new BestWarehouseAllocation
    {
        ShippingMethodType = ShippingOptimizationType.Economical,
        FulfillmentShipments = best.FulfillmentShipments
    };
}
private BestWarehouseAllocation FindFastestAllocation(
    List<WarehouseAllocationEvaluation> evaluations)
{
    var best = evaluations
        .OrderBy(x => x.MaxDeliveryDate)
        .ThenBy(x => x.TotalShippingCost)
        .ThenBy(x => x.ShipmentCount)
        .First();

    return new BestWarehouseAllocation
    {
        ShippingMethodType = ShippingOptimizationType.Fastest,
        FulfillmentShipments = best.FulfillmentShipments
    };
}

public List<BestWarehouseAllocation> GetBestAllocation(
    List<List<FulfillmentShipments>> allocations)
{
    var evaluations = EvaluateAllocations(allocations);

    var cheapest = FindCheapestAllocation(evaluations);

    var fastest = FindFastestAllocation(evaluations);

    return new List<BestWarehouseAllocation>
    {
        cheapest,
        fastest
    };
}

    public void OptimizeEconomicalShipping(List<List<FulfillmentShipments>> rates)
    {
        foreach(var warehouseGroup in rates)
        {
            foreach(var warehouse in warehouseGroup)
            {
                foreach(var shipment in warehouse.FulfillmentParcels)
                {
                   var cheapestShippingRate = shipment.ShippingRates.MinBy(x=>x.Rate);
                   cheapestShippingRate.Method = ShippingMethodType.Economy;
                   shipment.ShippingRates.Add(cheapestShippingRate);
                }
            }
        }
    }

    public void OptimizeSpeedShipping(List<List<FulfillmentShipments>> rates)
    {
          foreach(var warehouseGroup in rates)
        {
            foreach(var warehouse in warehouseGroup)
            {
                foreach(var shipment in warehouse.FulfillmentParcels)
                {
                   var fastestRate = shipment.ShippingRates.MinBy(x=>x.DeliveryDateGuaranteed);
                   fastestRate.Method = ShippingMethodType.Fastest;
                   shipment.ShippingRates.Add(fastestRate);
                }
            }
        }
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