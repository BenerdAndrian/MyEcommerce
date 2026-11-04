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
            // Hành trình của đơn = kiện giao của đơn; kiện đổi / trả (AftersaleId) có hành trình riêng ở yêu cầu đổi / trả
            .Where(x => x.OrderWarehouseShipment.OrderWarehouse.OrderId == orderId)
            .Where(x => x.OrderWarehouseShipment.AftersaleId == null)
            .OrderBy(x => x.OccuredAt)
            .ToListAsync();
    }

    // Multi-parcel shipment: compare with the same parcel's latest row (interleaved parcels no longer hide / repeat a step);
    // a parcel without rows yet falls back to legacy rows written before TrackingCode existed.
    public async Task<ShipmentTrackingEvent?> GetLatestAsync(int orderWarehouseShipmentId, string? trackingCode)
    {
        var rows = _dbSet.AsNoTracking().Where(x => x.OrderWarehouseShipmentId == orderWarehouseShipmentId);
        return await rows.Where(x => x.TrackingCode == trackingCode).OrderByDescending(x => x.OccuredAt).ThenByDescending(x => x.Id).FirstOrDefaultAsync()
            ?? await rows.Where(x => x.TrackingCode == null).OrderByDescending(x => x.OccuredAt).ThenByDescending(x => x.Id).FirstOrDefaultAsync();
    }
}
