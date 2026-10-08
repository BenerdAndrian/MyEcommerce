public class ShippingOptionService : IShippingOptionService
{
    private readonly IShippingAllocationService _shippingAllocationService;
    private readonly IShippingMethodAvailabilityService _shippingMethodAvailabilityService;
    private readonly ISuperFastShippingService _superFastShippingService;

    public ShippingOptionService(
        IShippingAllocationService shippingAllocationService,
        IShippingMethodAvailabilityService shippingMethodAvailabilityService,
        ISuperFastShippingService superFastShippingService)
    {
        _shippingAllocationService = shippingAllocationService;
        _shippingMethodAvailabilityService = shippingMethodAvailabilityService;
        _superFastShippingService = superFastShippingService;
    }

    public async Task<List<ItemShippingOptionDto>> GetItemShippingOptionsAsync(
        List<OrderItemDto> items,
        UserAddress userAddress)
    {
        var optimizedShipments =
            await _shippingAllocationService
                .CalculateShippingAllocationsAsync(
                    items,
                    userAddress);

        var bestAllocation =
            _shippingAllocationService
                .GetBestAllocation(optimizedShipments);

        var itemShippingOptions =
            _shippingMethodAvailabilityService
                .GetItemShippingOptions(bestAllocation);

        var superFastOptions =
            await _superFastShippingService
                .GetSuperFastOptionsAsync(
                    items,
                    userAddress);

        MergeSuperFastOptions(
            itemShippingOptions,
            superFastOptions);

        return itemShippingOptions;
    }

     private void MergeSuperFastOptions(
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