public interface IShippingMethodAvailabilityService
{
    List<ItemShippingOptionDto> GetItemShippingOptions(
        List<BestWarehouseAllocation> locations);
}