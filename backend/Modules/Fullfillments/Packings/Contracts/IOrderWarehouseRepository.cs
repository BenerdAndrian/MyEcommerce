public interface IOrderWarehouseRepository : IBaseRepository<OrderWarehouse>
{
    Task<OrderWarehouse?> GetOrderWarehouseAsync(
        int orderId,
        int warehouseId,
        CancellationToken cancellationToken = default);

    // Shipment của warehouse cần mua lại label
    Task<List<OrderWarehouseShipment>> GetShipmentsNeedReplacementAsync(
        int warehouseId,
        CancellationToken cancellationToken = default);
}
