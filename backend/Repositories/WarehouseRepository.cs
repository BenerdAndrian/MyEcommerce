using ef;
using es;

public class WarehouseRepository
    : BaseRepository<Warehouse>, IWarehouseRepository
{
    public WarehouseRepository(StoreDbContext context)
        : base(context)
    {
    }
}