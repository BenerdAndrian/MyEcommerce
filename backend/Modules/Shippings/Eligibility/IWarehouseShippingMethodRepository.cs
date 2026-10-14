public interface IWarehouseShippingMethodRepository
    : IBaseRepository<WarehouseShippingMethod>
{
    // Các phương thức vận chuyển warehouse đang hỗ trợ (cả 2 phía đều active)
    Task<List<WarehouseShippingMethod>> GetEligibleMethodsByWarehouseId(int warehouseId);
}
