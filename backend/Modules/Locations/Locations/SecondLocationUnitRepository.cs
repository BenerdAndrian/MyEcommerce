using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class SecondLocationUnitRepository : BaseRepository<Ward>,ISecondLocationRepository
{
    public SecondLocationUnitRepository(StoreDbContext context) : base(context){}
    public async Task<List<Ward>> GetSecondLocationUnitByProvinceId(int CountryId, int firstUnitId)
    {
        // Tỉnh phải thuộc đúng quốc gia trên route (trước đây bỏ qua CountryId); sắp xếp theo tên cho UI ổn định
        return await _dbSet.Where(x => x.ProvinceId == firstUnitId && x.Province.CountryId == CountryId)
            .OrderBy(x => x.FullName).ToListAsync();
    }
}