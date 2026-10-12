public class SuperFastShippingService
    : ISuperFastShippingService
{
    private readonly IWarehouseAllocationService
        _warehouseAllocationService;

    private readonly IShippingMethodIntegrationCalculationService
        _shippingMethodIntegrationCalculationService;

    private readonly IParcelFulfillmentService
        _parcelFulfillmentService;

    private readonly IShippingRateService
        _shippingRateService;

    public SuperFastShippingService(
        IWarehouseAllocationService warehouseAllocationService,
        IShippingMethodIntegrationCalculationService
            shippingMethodIntegrationCalculationService,
        IParcelFulfillmentService parcelFulfillmentService,
        IShippingRateService shippingRateService)
    {
        _warehouseAllocationService =
            warehouseAllocationService;

        _shippingMethodIntegrationCalculationService =
            shippingMethodIntegrationCalculationService;

        _parcelFulfillmentService =
            parcelFulfillmentService;

        _shippingRateService =
            shippingRateService;
    }

    public async Task<List<SuperFastItemShippingOptionDto>>
        GetSuperFastOptionsAsync(
            List<OrderItemDto> items,
            UserAddress userAddress)
    {
        var result =
            new List<SuperFastItemShippingOptionDto>();

        foreach (var item in items)
        {
            var option =
                await GetSuperFastOptionForItemAsync(
                    item,
                    userAddress);

            if (option != null)
            {
                result.Add(option);
            }
        }

        return result;
    }

    private async Task<SuperFastItemShippingOptionDto?>
    GetSuperFastOptionForItemAsync(
        OrderItemDto item,
        UserAddress userAddress)
{
    // Chỉ allocation cho item này
    var itemList = new List<OrderItemDto>
    {
        item
    };

    var fulfillmentPlan =
        await _warehouseAllocationService
            .GenerateFullfillmentPlanAsync(itemList);

     fulfillmentPlan =await FilterSuperFastAllocationsAsync(fulfillmentPlan,item,userAddress);
    
    if (!fulfillmentPlan.Any())
        return null;

    // Chạy tiếp pipeline giống normal
    var classifiedShipments =
        await _shippingMethodIntegrationCalculationService
            .ShipmentClassified(
                fulfillmentPlan,
                userAddress);

    var parcelFulfillment =
        await _parcelFulfillmentService
            .IntegrateParcelSpecs(
                classifiedShipments);

    var shipmentFulfillment =
        FulfillShipments(parcelFulfillment);

    var shippingRates =
        await _shippingRateService
            .GetShippingRatesAsync(
                shipmentFulfillment,
                userAddress);


    // Tìm candidate SuperFast
    var candidates =
        BuildSuperFastCandidates(
            shippingRates,
            item);


    if (!candidates.Any())
        return null;


    // Chọn candidate tốt nhất
    var best =
        SelectBestSuperFastCandidate(
            candidates);


    if (best == null)
        return null;


    return new SuperFastItemShippingOptionDto
    {
        ProductVariantId =
            item.ProductVariantId,

        Quantity =
            item.Quantity,

        ShippingMethod =
            BuildShippingMethodForOptedAllocation(best),

        Fulfillment =
            best.Fulfillment
    };
}

private ItemShippingMethodDto BuildShippingMethodForOptedAllocation(
    SuperFastCandidate candidate)
{
    var rates = candidate.Fulfillment
        .SelectMany(x => x.FulfillmentParcels)
        .SelectMany(x => x.ShippingReponse.Rates)
        .Where(x => x.Method == ShippingMethodType.Superfast)
        .ToList();

    return new ItemShippingMethodDto
    {
        Method = ShippingMethodType.Superfast,

        TotalShippingFee =
            rates.Sum(x => x.Rate),

        MaxDeliveryDays =
            rates.Max(x =>
                x.DeliveryDays ?? int.MaxValue)
    };
}

//kiểm tra warehouse có eligible ko
private async Task<bool>
    IsSuperFastEligibleAsync(
        FullFillWarehouse warehouse,
        OrderItemDto item,
        UserAddress userAddress)
{
    // 1. Warehouse hỗ trợ SuperFast
    var methods =
        await _warehouseShippingMethodRepository
            .GetEligibleMethodsByWarehouseId(
                warehouse.Warehouse.WarehouseID);

    var supportsSuperFast =
        methods.Any(x =>
            x.ShippingMethod.ShippingMethodType == ShippingMethodType.Superfast);

    if (!supportsSuperFast)
        return false;


    // 2. Product có cho phép SuperFast
    var productAllowed =
        await _shippingEligibilityService
            .IsProductAllowedAsync(
                item.ProductVariantId,
                ShippingMethodType.Superfast);

    if (!productAllowed)
        return false;


    // 4. Distance / SLA / cutoff
    var distanceValid =
        await _shippingEligibilityService
            .IsDistanceValidAsync(
                warehouse.Warehouse,
                userAddress,
                ShippingMethodType.Superfast);

    if (!distanceValid)
        return false;


    return true;
}

private List<SuperFastCandidate>
    BuildSuperFastCandidates(
        List<List<FulfillmentShipments>> allocations,
        OrderItemDto item)
{
    var result = new List<SuperFastCandidate>();

    foreach (var allocation in allocations)
    {
        var isSuperFastEligible = true;

        foreach (var warehouse in allocation)
        {
            var hasSuperFast =
                IsSuperFastSlaSatisfied(
                    warehouse.FulfillmentParcels);

            if (!hasSuperFast)
            {
                isSuperFastEligible = false;
                break;
            }
        }

        if (!isSuperFastEligible)
            continue;

        result.Add(
            new SuperFastCandidate
            {
                ProductVariantId = item.ProductVariantId,

                Quantity = item.Quantity,

                Fulfillment = allocation
            });
    }

    return result;
}

private bool IsSuperFastSlaSatisfied(
    List<FulfillmentParcel> shipments)
{
    foreach (var shipment in shipments)
    {
        var bestRate = shipment.ShippingReponse.Rates
            .Where(x => x.DeliveryDays.HasValue)
            .OrderBy(x => x.DeliveryDays)
            .ThenBy(x => x.Rate)
            .FirstOrDefault();

        if (bestRate == null)
            return false;

        if (bestRate.DeliveryDays > MaxDeliveryDays)
            return false;

        bestRate.Method = ShippingMethodType.Superfast;

        shipment.ShippingReponse.Rates.Clear();
        shipment.ShippingReponse.Rates.Add(bestRate);
    }

    return true;
}


private List<ShippingRateResultClassified>? GetSuperFastRatesForEntireItem(
    List<FulfillmentParcel> shipments,
    int productVariantId)
{
    var itemShipments = shipments
        .Where(shipment =>
            shipment.Parcels
                .SelectMany(parcel => parcel.Items)
                .Any(item =>
                    item.ProductVariantId == productVariantId))
        .ToList();

    if (!itemShipments.Any())
        return null;

    var rates = new List<ShippingRateResultClassified>();

    foreach (var shipment in itemShipments)
    {
        var rate = shipment.ShippingReponse.Rates
            .FirstOrDefault(x =>
                x.Method == ShippingMethodType.Superfast);

        if (rate == null)
            return null;

        rates.Add(rate);
    }

    return rates;
}

//trong các allocation có superfast available thì tối ưu allocation có phí thấp nhất, nếu bằng phí thì lấy maxdeliverydays nhỏ nhất.
private SuperFastCandidate?
    SelectBestSuperFastCandidate(
        List<SuperFastCandidate> candidates)
{
    if (!candidates.Any())
        return null;

    return candidates
        .OrderBy(x =>
            x.Fulfillment
                .SelectMany(warehouse =>
                    warehouse.FulfillmentParcels)
                .Sum(shipment =>
                    shipment.ShippingReponse.Rates
                        .Where(rate =>
                            rate.Method ==
                            ShippingMethodType.Superfast)
                        .Sum(rate => rate.Rate)))
        .ThenBy(x =>
            x.Fulfillment
                .SelectMany(warehouse =>
                    warehouse.FulfillmentParcels)
                .Max(shipment =>
                    shipment.ShippingReponse.Rates
                        .Where(rate =>
                            rate.Method ==
                            ShippingMethodType.Superfast)
                        .Max(rate =>
                            rate.DeliveryDays ??
                            int.MaxValue)))
        .First();
}

private async Task<List<List<FullFillWarehouse>>>
    FilterSuperFastAllocationsAsync(
        List<List<FullFillWarehouse>> fulfillmentPlan,
        OrderItemDto item,
        UserAddress userAddress)
{
    var result =
        new List<List<FullFillWarehouse>>();

    foreach (var allocation in fulfillmentPlan)
    {
        var isEligible = true;

        foreach (var warehouse in allocation)
        {
            var eligible =
                await IsSuperFastEligibleAsync(
                    warehouse,
                    item,
                    userAddress);

            if (!eligible)
            {
                isEligible = false;
                break;
            }
        }

        if (isEligible)
        {
            result.Add(allocation);
        }
    }

    return result;
}
}

//một allocation thỏa superfast
public class SuperFastCandidate
{
    public int ProductVariantId { get; set; }

    public int Quantity { get; set; }

    public List<FulfillmentShipments> Fulfillment { get; set; } = [];
}