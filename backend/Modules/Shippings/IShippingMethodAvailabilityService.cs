public interface IShippingMethodAvailabilityService
{
    Task<List<ItemShippingOptionDto>> GetItemShippingOptionsAsync(
        List<BestWarehouseAllocation> locations);
}
