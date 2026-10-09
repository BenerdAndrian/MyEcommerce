
public interface IOrderWarehouseRepository : IBaseRepository<OrderWarehouse>
{
    Task<OrderWarehouse?> GetOrderWarehouseAsync(
        int orderId,
        int? warehouseId);

    Task<int> GetMaxShipmentNumberAsync(
    int orderWarehouseId,
    CancellationToken cancellationToken);
    
    Task<List<OrderWarehouse>> GetByOrderIdAndWarehouseIds(int orderId, List<int> warehouseIds);
}