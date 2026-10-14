using ef;
using Microsoft.EntityFrameworkCore;

public class ShippingSystemConfigRepository
    : BaseRepository<ShippingSystemConfig>,
      IShippingSystemConfigRepository
{
    public ShippingSystemConfigRepository(StoreDbContext context)
        : base(context)
    {
    }

    public async Task<ShippingSystemConfig?> GetSystemConfigAsync()
    {
        return await _dbSet
            .AsNoTracking()
            .OrderByDescending(x => x.UpdatedAt)
            .ThenByDescending(x => x.Id)
            .FirstOrDefaultAsync();
    }
}
