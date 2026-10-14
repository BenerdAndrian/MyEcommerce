public interface IShippingOptionService
{
    Task<List<ItemShippingOptionDto>> GetItemShippingOptionsAsync(
        List<OrderItemDto> items,
        UserAddress userAddress);
    
    // Như GetItemShippingOptionsAsync nhưng trả kèm allocation gốc (dùng khi đặt hàng)
    Task<ShippingPlan> BuildShippingPlanAsync(
        List<OrderItemDto> items,
        UserAddress userAddress);

    void MergeSuperFastOptions(
    List<ItemShippingOptionDto> itemShippingOptions,
    List<SuperFastItemShippingOptionDto> superFastOptions);
}