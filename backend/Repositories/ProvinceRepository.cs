using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class ProvinceRepository
    : BaseRepository<Province>,
      IProvinceRepository
{
     public ProvinceRepository(StoreDbContext context)
        : base(context)
    {
    }

    public async Task<List<Province>> GetAllProvincesByCountryId(int countryId)
    {
        return await _dbSet.Where(x=>x.CountryId == countryId).ToListAsync();
    }
}