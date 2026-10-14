using ef;

public class UnitOfWork : IUnitOfWork
{
    private readonly StoreDbContext _context;

    public UnitOfWork(StoreDbContext context)
    {
        _context = context;
    }
    //Transaction: đảm bảo mọi tác vụ nhỏ trong một nghiệp vụ lớn được làm thành công(đồng bộ), một tác vụ fail -> toàn bộ mọi tác vụ trong nghiệp vụ fail và được roll back data
    //Tạo transaction
    public async Task BeginTransactionAsync()
    {
        await _context.Database.BeginTransactionAsync();
    }

    public bool HasActiveTransaction => _context.Database.CurrentTransaction != null;

    //kết thúc transaction khi thành công
    public async Task CommitTransactionAsync()
    {
        await _context.Database.CurrentTransaction!.CommitAsync();
    }

    //rollback lại toàn bộ transaction
    public async Task RollbackTransactionAsync()
    {
        //currentTransaction == null nếu chưa gọi beginTransaction, nếu gọi rollback trên transaction null sẽ bị lỗi nullReference nên phải check null
        if (_context.Database.CurrentTransaction != null)
        {
            await _context.Database.CurrentTransaction.RollbackAsync();
        }
    }
    // cập nhật lên database
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return _context.SaveChangesAsync(cancellationToken);
    }

    public void ClearChangeTracker()
    {
        _context.ChangeTracker.Clear();
    }
}
