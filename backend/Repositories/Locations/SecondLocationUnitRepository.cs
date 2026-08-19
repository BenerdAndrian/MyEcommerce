using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class SecondLocationUnitRepository : BaseRepository<Ward>,ISecondLocationRepository
{
    public SecondLocationUnitRepository(StoreDbContext context) : base(context){}
    public async Task<List<Ward>> GetSecondLocationUnitByProvinceId(int provinceId)
    {
        return await _dbSet.Where(x=>x.ProvinceId == provinceId).ToListAsync();
    }
}