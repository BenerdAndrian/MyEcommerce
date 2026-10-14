using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class ShipmentMethodRepository
    : BaseRepository<ShippingMethod>, IShipmentMethodRepository
{
    public ShipmentMethodRepository(StoreDbContext context)
        : base(context)
    { }

    public async Task<List<ShippingMethod>> GetForCheckoutReconcileAsync(List<int> shippingMethodIds)
    {
        if (shippingMethodIds.Count == 0)
            return [];

        return await _dbSet
            .AsNoTracking()
            .Where(x => shippingMethodIds.Contains(x.Id))
            .ToListAsync();
    }

    public async Task<ShippingMethod?> GetSuperFastMethod()
    {
        return await _dbSet
            .AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.ShipmentMethodType == ShippingMethodType.Superfast &&
                x.IsActive);
    }
}