
using ef;

public class AfterSaleImageRepository : BaseRepository<AfterSaleImages>, IAfterSaleImageRepository
{
    public AfterSaleImageRepository(StoreDbContext context) : base(context)
    {
    }
    public async Task AddRangeAsync(List<AfterSaleImages> afterImages)
    {
        await _dbSet.AddRangeAsync(afterImages);
    }
}