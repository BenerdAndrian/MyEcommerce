using ef;
using Microsoft.EntityFrameworkCore;

public class WarehouseShippingMethodRepository
    : BaseRepository<WarehouseShippingMethod>,
      IWarehouseShippingMethodRepository
{
    public WarehouseShippingMethodRepository(StoreDbContext context)
        : base(context)
    {
    }

    public async Task<List<WarehouseShippingMethod>> GetEligibleMethodsByWarehouseId(
        int warehouseId)
    {
        return await _dbSet
            .AsNoTracking()
            .Include(x => x.ShippingMethod)
            .Where(x =>
                x.WarehouseId == warehouseId &&
                x.IsActive &&
                x.ShippingMethod.IsActive)
            .ToListAsync();
    }
}
