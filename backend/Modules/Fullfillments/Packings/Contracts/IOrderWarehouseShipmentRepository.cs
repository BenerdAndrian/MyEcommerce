public interface IOrderWarehouseShipmentRepository
    : IBaseRepository<OrderWarehouseShipment>
{
    Task<List<OrderWarehouseShipment>> GetByOrderIdAsync(int orderId);
    Task<OrderWarehouseShipment> GetReturnShipmentByAfterSaleAsync(int aftersaleId, int warehouseId);
    Task<List<OrderWarehouseShipment>>
    GetDeliveryShipmentsByAfterSaleIdAsync(
        int afterSaleId);
}