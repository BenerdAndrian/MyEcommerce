public class SuperFastShippingService
    : ISuperFastShippingService
{
    private readonly IWarehouseAllocationService
        _warehouseAllocationService;

    private readonly IShippingMethodIntegrateCalculation
        _shippingMethodIntegrationCalculationService;

    private readonly IFulfillmentService
        _parcelFulfillmentService;

    private readonly IShippingRateService
        _shippingRateService;

    private readonly IWarehouseShippingMethodRepository
        _warehouseShippingMethodRepository;

    private readonly IShipmentMethodRepository
        _shipmentMethodRepository;

    public SuperFastShippingService(
        IWarehouseAllocationService warehouseAllocationService,
        IShippingMethodIntegrateCalculation
            shippingMethodIntegrationCalculationService,
        IFulfillmentService parcelFulfillmentService,
        IShippingRateService shippingRateService,
        IWarehouseShippingMethodRepository warehouseShippingMethodRepository,
        IShipmentMethodRepository shipmentMethodRepository)
    {
        _warehouseShippingMethodRepository =
            warehouseShippingMethodRepository;

        _shipmentMethodRepository =
            shipmentMethodRepository;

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
            UserAddress userAddress,
            IReadOnlyDictionary<int, decimal>? insuredUnitValues = null,
            StockCredit? stockCredit = null)
    {
        var result =
            new List<SuperFastItemShippingOptionDto>();

        // Admin chưa cấu hình phương thức hỏa tốc → không có option hỏa tốc
        var superFastMethod =
            await _shipmentMethodRepository.GetSuperFastMethod();

        if (superFastMethod == null)
            return result;

        foreach (var item in items)
        {
            var option =
                await GetSuperFastOptionForItemAsync(
                    item,
                    userAddress,
                    superFastMethod,
                    insuredUnitValues,
                    stockCredit);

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
        UserAddress userAddress,
        es.ShippingMethod superFastMethod,
        IReadOnlyDictionary<int, decimal>? insuredUnitValues,
        StockCredit? stockCredit)
{
    // Chỉ allocation cho item này
    var itemList = new List<OrderItemDto>
    {
        item
    };

    var fulfillmentPlan =
        await _warehouseAllocationService
            .GenerateFullfillmentPlanAsync(itemList, stockCredit);

     fulfillmentPlan =await FilterSuperFastAllocationsAsync(fulfillmentPlan,userAddress,superFastMethod);
    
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
        FulfillmentShipmentBuilder.Build(parcelFulfillment);

    var shippingRates =
        await _shippingRateService
            .GetShippingRatesAsync(
                shipmentFulfillment,
                userAddress,
                insuredUnitValues);


    // Tìm candidate SuperFast
    var candidates =
        BuildSuperFastCandidates(
            shippingRates,
            item,
            superFastMethod);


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

    // Allocation hỏa tốc chỉ chứa item này nên item trả trọn rate của các shipment
    return new ItemShippingMethodDto
    {
        Method = ShippingMethodType.Superfast,

        TotalShippingFee =
            rates.Sum(x => x.Rate),

        Currency = rates.FirstOrDefault()?.Currency ?? string.Empty,

        MaxDeliveryDays =
            rates.Max(x =>
                x.DeliveryDays ?? int.MaxValue)
    };
}

//kiểm tra warehouse có eligible ko:
//warehouse hỗ trợ hỏa tốc + khoảng cách tới khách nằm trong MaxDistance của phương thức.
//(Chưa có dữ liệu giới hạn hỏa tốc theo từng sản phẩm nên chưa kiểm tra cấp sản phẩm.)
private async Task<bool>
    IsSuperFastEligibleAsync(
        FullFillWarehouse warehouse,
        UserAddress userAddress,
        es.ShippingMethod superFastMethod)
{
    var methods =
        await _warehouseShippingMethodRepository
            .GetEligibleMethodsByWarehouseId(
                warehouse.Warehouse.WarehouseID);

    var supportsSuperFast =
        methods.Any(x =>
            x.ShippingMethod.ShipmentMethodType == ShippingMethodType.Superfast);

    if (!supportsSuperFast)
        return false;

    var distance = GeoDistanceCalculator.HaversineDistanceKm(
        warehouse.Warehouse.Latitude,
        warehouse.Warehouse.Longitude,
        userAddress.Latitude,
        userAddress.Longitude);

    // Không xác định được khoảng cách → không đảm bảo được hỏa tốc
    if (distance == null)
        return false;

    if (superFastMethod.MaxDistance.HasValue &&
        distance > superFastMethod.MaxDistance.Value)
        return false;

    return true;
}

private List<SuperFastCandidate>
    BuildSuperFastCandidates(
        List<List<FulfillmentShipments>> allocations,
        OrderItemDto item,
        es.ShippingMethod superFastMethod)
{
    var result = new List<SuperFastCandidate>();

    foreach (var allocation in allocations)
    {
        var isSuperFastEligible = true;

        foreach (var warehouse in allocation)
        {
            var hasSuperFast =
                IsSuperFastSlaSatisfied(
                    warehouse.FulfillmentParcels,
                    superFastMethod.MaxDeliveryDates);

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

private static bool IsSuperFastSlaSatisfied(
    List<FulfillmentParcel> shipments,
    int? maxDeliveryDays)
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

        if (maxDeliveryDays.HasValue &&
            bestRate.DeliveryDays > maxDeliveryDays.Value)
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
        UserAddress userAddress,
        es.ShippingMethod superFastMethod)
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
                    userAddress,
                    superFastMethod);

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