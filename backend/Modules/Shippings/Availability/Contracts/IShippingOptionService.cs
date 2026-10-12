public interface IShippingOptionService
{
    Task<List<ItemShippingOptionDto>> GetItemShippingOptionsAsync(
        List<OrderItemDto> items,
        UserAddress userAddress);
    
    void MergeSuperFastOptions(
    List<ItemShippingOptionDto> itemShippingOptions,
    List<SuperFastItemShippingOptionDto> superFastOptions);
}