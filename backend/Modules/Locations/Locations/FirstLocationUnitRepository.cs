using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class FirstLocationUnitRepository : BaseRepository<Province>,IFirstLocationRepository
{
    public FirstLocationUnitRepository(StoreDbContext context) : base(context){}
    public async Task<List<Province>> GetFirstLocationUnitByCountryId(int countryId)
    {
        return await _dbSet.Where(x => x.CountryId == countryId).OrderBy(x => x.FullName).ToListAsync();
    }

    

}