
using ef;
using Microsoft.EntityFrameworkCore;

public class OrderWarehouseRepository 
    : BaseRepository<OrderWarehouse>, IOrderWarehouseRepository
{
    public OrderWarehouseRepository(StoreDbContext _context)
        : base(_context)
    {
    }

     public async Task<OrderWarehouse?> GetOrderWarehouseAsync(
        int orderId,
        int warehouseId,
        CancellationToken cancellationToken)
    {
        return await _dbSet
            .AsNoTracking()
            .Include(x => x.Order)
            .Include(x => x.Warehouse)
            .Include(x => x.Items)
                .ThenInclude(x => x.OrderItem)
            .Include(x => x.Shipments)
                .ThenInclude(x => x.Parcels)
            .FirstOrDefaultAsync(
                x =>
                    x.OrderId == orderId &&
                    x.WarehouseId == warehouseId,
                cancellationToken);
    }

public async Task<int> GetMaxShipmentNumberAsync(
    int orderWarehouseId,
    CancellationToken cancellationToken)
{
    var orderWarehouse = await _dbSet
        .Include(x => x.Shipments)
        .FirstOrDefaultAsync(
            x => x.Id == orderWarehouseId,
            cancellationToken);

    if (orderWarehouse == null)
        return 1;

    return orderWarehouse.Shipments.Count + 1;
}
}