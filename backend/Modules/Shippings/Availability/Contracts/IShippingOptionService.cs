public interface IShippingOptionService
{
    // insuredUnitValues: khách chọn mua bảo hiểm vận chuyển (giá trị 1 đơn vị theo variant); null = không
    Task<List<ItemShippingOptionDto>> GetItemShippingOptionsAsync(
        List<OrderItemDto> items,
        UserAddress userAddress,
        IReadOnlyDictionary<int, decimal>? insuredUnitValues = null);
    
    // Như GetItemShippingOptionsAsync nhưng trả kèm allocation gốc (dùng khi đặt hàng).
    // stockCredit: tồn chính đơn đang giữ, coi như dùng được (đổi địa chỉ lập phương án trước khi trả tồn cũ)
    Task<ShippingPlan> BuildShippingPlanAsync(
        List<OrderItemDto> items,
        UserAddress userAddress,
        IReadOnlyDictionary<int, decimal>? insuredUnitValues = null,
        StockCredit? stockCredit = null);

    void MergeSuperFastOptions(
    List<ItemShippingOptionDto> itemShippingOptions,
    List<SuperFastItemShippingOptionDto> superFastOptions);
}