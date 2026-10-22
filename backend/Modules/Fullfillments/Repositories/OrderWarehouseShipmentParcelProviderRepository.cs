
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ef;
using Microsoft.EntityFrameworkCore;

public class OrderWarehouseShipmentParcelProviderRepository
    : BaseRepository<OrderWarehouseShipmentParcelProvider>,
      IOrderWarehouseShipmentParcelProviderRepository
{
    public OrderWarehouseShipmentParcelProviderRepository(
        StoreDbContext context)
        : base(context)
    {
    }

    public async Task<OrderWarehouseShipmentParcelProvider?>
        GetByTrackingNumberAsync(
            string trackingNumber)
    {
        return await _dbSet
            .Include(x => x.Parcel)
                .ThenInclude(x => x.ParcelItems)
            .Include(x => x.Parcel)
                .ThenInclude(x => x.OrderWarehouseShipment)
                    .ThenInclude(x => x.OrderWarehouse)
            .FirstOrDefaultAsync(x => x.TrackingNumber == trackingNumber);
    }
}