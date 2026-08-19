using ef;
using es;

public class CountriesRepository : BaseRepository<Countries>,ICountriesRepository
{
    public CountriesRepository(StoreDbContext context) : base(context){}

}