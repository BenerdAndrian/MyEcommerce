
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ef;
using Microsoft.EntityFrameworkCore;

public class OrderWarehouseShipmentProviderRepository
    : BaseRepository<OrderWarehouseShipmentProvider>,
      IOrderWarehouseShipmentProviderRepository
{
    public OrderWarehouseShipmentProviderRepository(
        StoreDbContext context)
        : base(context)
    {
    }

    public async Task<OrderWarehouseShipmentProvider?>
        GetByShipmentIdAndProviderAsync(
            int orderWarehouseShipmentId,
            string provider)
    {
        return await _dbSet
            .Include(x => x.Parcels)
            .FirstOrDefaultAsync(x =>
                x.OrderWarehouseShipmentId == orderWarehouseShipmentId &&
                x.Provider == provider);
    }

    public async Task<List<OrderWarehouseShipmentProvider>>
        GetByShipmentIdAsync(
            int orderWarehouseShipmentId)
    {
        return await _dbSet
            .Where(x =>
                x.OrderWarehouseShipmentId == orderWarehouseShipmentId)
            .Include(x => x.Parcels)
            .ToListAsync();
    }
}