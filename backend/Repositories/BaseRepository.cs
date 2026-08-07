using ef;

public class BaseRepository
{
    protected readonly StoreDbContext _storeDbContext;
    public BaseRepository(StoreDbContext storeDbContext)
    {
        _storeDbContext = storeDbContext;
    }

    public async Task SaveChangesAsync()
    {
        await _storeDbContext.SaveChangesAsync();
    }
}