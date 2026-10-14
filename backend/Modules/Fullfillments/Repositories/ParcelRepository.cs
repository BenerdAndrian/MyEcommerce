using ef;
using Microsoft.EntityFrameworkCore;

public class ParcelRepository
    : BaseRepository<Parcel>,
      IParcelRepository
{
    public ParcelRepository(StoreDbContext context)
        : base(context)
    {
    }

    public async Task<List<Parcel>> GetByShipmentIdAsync(
        int shipmentId)
    {
        return await _dbSet
            .AsNoTracking()
            .Where(x => x.OrderWarehouseShipmentId == shipmentId)
            .ToListAsync();
    }

    public async Task<Parcel?> GetByIdWithShipmentAsync(
        int shipmentId,
        int parcelId)
    {
        return await _dbSet
            .Include(x => x.OrderWarehouseShipment)
            .FirstOrDefaultAsync(x =>
                x.Id == parcelId &&
                x.OrderWarehouseShipmentId == shipmentId);
    }
}