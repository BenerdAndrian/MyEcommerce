using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class ShipmentRepository
    : BaseRepository<Shipment>, IShipmentRepository
{
    public ShipmentRepository(StoreDbContext context)
        : base(context)
    {}
    
    public async Task<List<Shipment>?> GetByOrderId(int orderId)
    {
        return await _dbSet.Where(x=>x.OrderId == orderId).ToListAsync();
    }
    
}