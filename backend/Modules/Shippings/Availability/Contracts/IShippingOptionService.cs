public interface IShippingOptionService
{
    Task<List<ItemShippingOptionDto>> GetItemShippingOptionsAsync(
        List<OrderItemDto> items,
        UserAddress userAddress);
}