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
        CancellationToken cancellationToken = default)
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

    public async Task<List<OrderWarehouse>> GetByOrderIdAndWarehouseIds(
        int orderId,
        List<int> warehouseIds)
    {
        return await _dbSet
            .Where(x =>
                x.OrderId == orderId &&
                warehouseIds.Contains(x.WarehouseId))
            .ToListAsync();
    }

    public async Task<List<OrderWarehouseShipment>> GetShipmentsNeedReplacementAsync(
        int warehouseId,
        CancellationToken cancellationToken = default)
    {
        return await _storeDbContext.Set<OrderWarehouseShipment>()
            .AsNoTracking()
            .Include(x => x.OrderWarehouse)
                .ThenInclude(x => x.Warehouse)
            .Where(x =>
                x.OrderWarehouse.WarehouseId == warehouseId &&
                x.LabelPurchaseStatus == LabelPurchaseStatus.NeedsReplacement)
            .ToListAsync(cancellationToken);
    }
}
