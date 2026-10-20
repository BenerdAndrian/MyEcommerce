using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class ShipmentMethodRepository
    : BaseRepository<ShippingMethod>, IShipmentMethodRepository
{
    public ShipmentMethodRepository(StoreDbContext context)
        : base(context)
    { }

    public async Task<ShippingMethod?> GetSuperFastMethod()
    {
        return await _dbSet
            .AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.ShipmentMethodType == ShippingMethodType.Superfast &&
                x.IsActive);
    }
}