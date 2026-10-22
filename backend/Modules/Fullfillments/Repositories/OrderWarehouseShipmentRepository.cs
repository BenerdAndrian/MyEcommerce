using ef;
using Microsoft.EntityFrameworkCore;

public class OrderWarehouseShipmentRepository
    : BaseRepository<OrderWarehouseShipment>, IOrderWarehouseShipmentRepository
{
    public OrderWarehouseShipmentRepository(StoreDbContext context)
        : base(context)
    {
    }

    public async Task<List<OrderWarehouseShipment>> GetByOrderIdAsync(int orderId)
    {
        return await _dbSet
            .Include(x => x.Parcels)
                .ThenInclude(p => p.ParcelItems)
            .Where(x=>x.OrderWarehouse.OrderId == orderId)
            .ToListAsync();
    }
}
