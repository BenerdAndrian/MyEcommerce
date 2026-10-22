public interface IOrderWarehouseShipmentRepository
    : IBaseRepository<OrderWarehouseShipment>
{
    Task<List<OrderWarehouseShipment>> GetByOrderIdAsync(int orderId);
}
