using ef;
using Microsoft.EntityFrameworkCore;

public class ShipmentTrackingEventsRepository : BaseRepository<ShipmentTrackingEvent>, IShipmentTrackingEventsRepository
{
    public ShipmentTrackingEventsRepository(StoreDbContext context) : base(context){}

    public async Task<List<ShipmentTrackingEvent>> GetByOrderWarehouseShipmentIdAsync(
        int orderWarehouseShipmentId)
    {
        return await _dbSet
            .AsNoTracking()
            .Where(x => x.OrderWarehouseShipmentId == orderWarehouseShipmentId)
            .OrderBy(x => x.OccuredAt)
            .ToListAsync();
    }

    public async Task<List<ShipmentTrackingEvent>> GetByOrderIdAsync(int orderId)
    {
        return await _dbSet
            .AsNoTracking()
            .Where(x => x.OrderWarehouseShipment.OrderWarehouse.OrderId == orderId)
            .OrderBy(x => x.OccuredAt)
            .ToListAsync();
    }

    public Task<ShipmentTrackingEvent?> GetLatestAsync(int orderWarehouseShipmentId) =>
        _dbSet
            .AsNoTracking()
            .Where(x => x.OrderWarehouseShipmentId == orderWarehouseShipmentId)
            .OrderByDescending(x => x.OccuredAt)
            .ThenByDescending(x => x.Id)
            .FirstOrDefaultAsync();
}
