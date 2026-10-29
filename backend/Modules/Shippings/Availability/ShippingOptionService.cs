public class ShippingOptionService : IShippingOptionService
{
    private readonly IShippingAllocationService _shippingAllocationService;
    private readonly IShippingMethodAvailabilityService _shippingMethodAvailabilityService;
    private readonly ISuperFastShippingService _superFastShippingService;
    private readonly IShippingCalculationService _shippingCalculationService;
    private readonly IAddOnPackagingScope _packagingScope;
    private readonly ISellableStock _sellableStock;

    public ShippingOptionService(
        IShippingAllocationService shippingAllocationService,
        IShippingMethodAvailabilityService shippingMethodAvailabilityService,
        ISuperFastShippingService superFastShippingService,
        IShippingCalculationService shippingCalculationService,
        IAddOnPackagingScope packagingScope,
        ISellableStock sellableStock)
    {
        _sellableStock = sellableStock;
        _packagingScope = packagingScope;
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
        // s15r: quy cách đơn vị của dòng có add-on đóng gói (hộp quà…) dùng cho cả phương án này
        _packagingScope.Set(items);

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

        // s15v F&B 1b (FB17): món làm khi gọi chỉ giao hỏa tốc — bỏ các cách giao khác của dòng món (đặt hàng kiểm lại theo đúng danh sách này)
        var dishes = await _sellableStock.MadeToOrderAsync(items.Select(x => x.ProductVariantId).ToList());
        foreach (var option in itemShippingOptions.Where(x => dishes.Contains(x.ProductVariantId)))
            option.ShippingMethods.RemoveAll(x => !OrderLineStockRules.AllowsDelivery(x.Method));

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