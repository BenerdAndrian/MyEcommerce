using ef;

public class UnitOfWork : IUnitOfWork
{
    private readonly StoreDbContext _context;

    public UnitOfWork(StoreDbContext context)
    {
        _context = context;
    }

    public Task<int> SaveChangesAsync()
    {
        return _context.SaveChangesAsync();
    }
}