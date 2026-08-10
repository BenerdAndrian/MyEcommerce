using ef;

public class InventoryTransactionRepository : BaseRepository<InventoryTransaction>, IInventoryTransactionRepository
{
    public InventoryTransactionRepository(StoreDbContext storeDbContext) : base(storeDbContext)
    {
    }
}