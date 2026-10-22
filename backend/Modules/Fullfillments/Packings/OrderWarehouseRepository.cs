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
