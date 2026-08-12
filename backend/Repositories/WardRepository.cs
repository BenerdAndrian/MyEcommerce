using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class WardRepository
    : BaseRepository<Ward>,
      IWardRepository
{
     public WardRepository(StoreDbContext context)
        : base(context)
    {
    }

    public async Task<List<Ward>> GetAllWardsByProvinceId(int provinceId)
    {
        return await _dbSet.Where(x=>x.ProvinceId == provinceId).ToListAsync();
    }

    public async Task<bool> IsValidWardAsync(int? wardId, int? provinceId)
    {
        return await _dbSet.AnyAsync(x=>x.WardId == wardId && x.ProvinceId == provinceId);
    }
}