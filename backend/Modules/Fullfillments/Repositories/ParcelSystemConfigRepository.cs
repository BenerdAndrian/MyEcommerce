using ef;
using Microsoft.EntityFrameworkCore;

public class ParcelSystemConfigRepository
    : BaseRepository<ParcelSystemConfig>,
      IParcelSystemConfigRepository
{
    public ParcelSystemConfigRepository(StoreDbContext context)
        : base(context)
    {
    }

    public async Task<ParcelSystemConfig?> GetCurrentAsync()
    {
        return await _dbSet
            .AsNoTracking()
            .OrderByDescending(x => x.UpdatedAt)
            .ThenByDescending(x => x.Id)
            .FirstOrDefaultAsync();
    }
}
