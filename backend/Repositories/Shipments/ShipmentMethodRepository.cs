using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class ShipmentMethodRepository
    : BaseRepository<ShippingMethod>, IShipmentMethodRepository
{
    public ShipmentMethodRepository(StoreDbContext context)
        : base(context)
    {}
        
    
}