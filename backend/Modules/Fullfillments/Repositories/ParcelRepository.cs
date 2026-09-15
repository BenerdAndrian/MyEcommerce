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
            .Where(x => x.ShipmentId == shipmentId)
            .ToListAsync();
    }

    public async Task<Parcel?> GetByIdWithShipmentAsync(
        int shipmentId,
        int parcelId)
    {
        return await _dbSet
            .Include(x => x.Shipment)
            .FirstOrDefaultAsync(x =>
                x.Id == parcelId &&
                x.ShipmentId == shipmentId);
    }
}