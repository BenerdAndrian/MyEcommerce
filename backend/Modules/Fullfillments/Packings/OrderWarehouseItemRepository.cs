using ef;

public class OrderWarehouseItemRepository 
    : BaseRepository<OrderWarehouseItem>, IOrderWarehouseItemRepository
{
    public OrderWarehouseItemRepository(StoreDbContext _context)
        : base(_context)
    {
    }
}