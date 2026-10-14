public interface IOrderWarehouseRepository : IBaseRepository<OrderWarehouse>
{
    Task<OrderWarehouse?> GetOrderWarehouseAsync(
        int orderId,
        int warehouseId,
        CancellationToken cancellationToken = default);

    Task<int> GetMaxShipmentNumberAsync(
        int orderWarehouseId,
        CancellationToken cancellationToken);

    Task<List<OrderWarehouse>> GetByOrderIdAndWarehouseIds(int orderId, List<int> warehouseIds);

    // Shipment của warehouse cần mua lại label
    Task<List<OrderWarehouseShipment>> GetShipmentsNeedReplacementAsync(
        int warehouseId,
        CancellationToken cancellationToken = default);
}
