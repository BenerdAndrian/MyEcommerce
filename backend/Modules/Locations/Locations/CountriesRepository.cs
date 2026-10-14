using Microsoft.EntityFrameworkCore;
using ef;
using es;

public class CountriesRepository : BaseRepository<Countries>,ICountriesRepository
{
    public CountriesRepository(StoreDbContext context) : base(context){}

    public async Task<Countries?> GetByNameAsync(string countryName)
    {
        var name = countryName.Trim();

        return await _dbSet.FirstOrDefaultAsync(x => x.CountryName == name);
    }

}