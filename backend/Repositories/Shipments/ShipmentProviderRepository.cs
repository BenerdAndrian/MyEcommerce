using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class ShipmentProviderRepository
    : BaseRepository<ShipmentProvider>, IShipmentProviderRepository
{
    public ShipmentProviderRepository(StoreDbContext context)
        : base(context)
    {}
        
    
}