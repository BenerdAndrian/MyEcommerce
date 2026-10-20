public class ShippingOptionService : IShippingOptionService
{
    private readonly IShippingAllocationService _shippingAllocationService;
    private readonly IShippingMethodAvailabilityService _shippingMethodAvailabilityService;
    private readonly ISuperFastShippingService _superFastShippingService;
    private readonly IShippingCalculationService _shippingCalculationService;

    public ShippingOptionService(
        IShippingAllocationService shippingAllocationService,
        IShippingMethodAvailabilityService shippingMethodAvailabilityService,
        ISuperFastShippingService superFastShippingService,
        IShippingCalculationService shippingCalculationService)
    {
        _shippingCalculationService = shippingCalculationService;
        _shippingAllocationService = shippingAllocationService;
        _shippingMethodAvailabilityService = shippingMethodAvailabilityService;
        _superFastShippingService = superFastShippingService;
    }

    public async Task<List<ItemShippingOptionDto>> GetItemShippingOptionsAsync(
        List<OrderItemDto> items,
        UserAddress userAddress,
        IReadOnlyDictionary<int, decimal>? insuredUnitValues = null)
    {
        return (await BuildShippingPlanAsync(items, userAddress, insuredUnitValues)).ItemOptions;
    }

    public async Task<ShippingPlan> BuildShippingPlanAsync(
        List<OrderItemDto> items,
        UserAddress userAddress,
        IReadOnlyDictionary<int, decimal>? insuredUnitValues = null,
        StockCredit? stockCredit = null)
    {
        var optimizedShipments =
            await _shippingAllocationService
                .CalculateShippingAllocationsAsync(
                    items,
                    userAddress,
                    insuredUnitValues,
                    stockCredit);

        var bestAllocation =
            _shippingCalculationService
                .GetBestAllocation(optimizedShipments);

        var itemShippingOptions =
            await _shippingMethodAvailabilityService.GetItemShippingOptionsAsync(bestAllocation);

        var superFastOptions =
            await _superFastShippingService
                .GetSuperFastOptionsAsync(
                    items,
                    userAddress,
                    insuredUnitValues,
                    stockCredit);

        MergeSuperFastOptions(
            itemShippingOptions,
            superFastOptions);

        return new ShippingPlan
        {
            ItemOptions = itemShippingOptions,
            BestAllocations = bestAllocation,
            SuperFastOptions = superFastOptions
        };
    }

    public void MergeSuperFastOptions(
    List<ItemShippingOptionDto> itemShippingOptions,
    List<SuperFastItemShippingOptionDto> superFastOptions)
{
    foreach (var superFastOption in superFastOptions)
    {
        var itemOption = itemShippingOptions
            .FirstOrDefault(x =>
                x.ProductVariantId ==
                superFastOption.ProductVariantId);

        if (itemOption == null)
            continue;

        if (superFastOption.ShippingMethod == null)
            continue;

        itemOption.ShippingMethods.Add(
            superFastOption.ShippingMethod);
    }
}

}