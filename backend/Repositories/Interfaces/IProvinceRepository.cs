using es;

public interface IProvinceRepository : IBaseRepository<Province>
{
    Task<List<Province>> GetAllProvincesByCountryId(int countryId);
}