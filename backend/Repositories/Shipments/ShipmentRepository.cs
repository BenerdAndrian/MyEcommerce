using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class ShipmentRepository
    : BaseRepository<Shipment>, IShipmentRepository
{
    public ShipmentRepository(StoreDbContext context)
        : base(context)
    {}
        
    
}