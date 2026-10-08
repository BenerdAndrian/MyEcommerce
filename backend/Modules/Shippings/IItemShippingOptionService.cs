public interface IItemShippingOptionService
{
    List<ItemShippingOptionDto> BuildItemShippingOptions(
        List<List<FulfillmentShipments>> allocations);
}