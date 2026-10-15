public interface IShippingOptionService
{
    // insuredUnitValues: khách chọn mua bảo hiểm vận chuyển (giá trị 1 đơn vị theo variant); null = không
    Task<List<ItemShippingOptionDto>> GetItemShippingOptionsAsync(
        List<OrderItemDto> items,
        UserAddress userAddress,
        IReadOnlyDictionary<int, decimal>? insuredUnitValues = null);
    
    // Như GetItemShippingOptionsAsync nhưng trả kèm allocation gốc (dùng khi đặt hàng)
    Task<ShippingPlan> BuildShippingPlanAsync(
        List<OrderItemDto> items,
        UserAddress userAddress,
        IReadOnlyDictionary<int, decimal>? insuredUnitValues = null);

    void MergeSuperFastOptions(
    List<ItemShippingOptionDto> itemShippingOptions,
    List<SuperFastItemShippingOptionDto> superFastOptions);
}