public interface IWarehouseShippingMethodRepository
    : IBaseRepository<WarehouseShippingMethod>
{
    // Các phương thức vận chuyển warehouse đang hỗ trợ (cả 2 phía đều active)
    Task<List<WarehouseShippingMethod>> GetEligibleMethodsByWarehouseId(int warehouseId);

    // s15v: trong các kho này, kho nào có ít nhất một phương thức dùng được (cùng điều kiện trên) → được phân bổ đơn giao
    Task<HashSet<int>> GetWarehouseIdsWithEligibleMethodsAsync(IReadOnlyCollection<int> warehouseIds);
}
