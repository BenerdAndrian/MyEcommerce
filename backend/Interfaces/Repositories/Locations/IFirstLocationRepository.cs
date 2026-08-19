using es;

public interface IFirstLocationRepository : IBaseRepository<Province>
{
    Task<List<Province>> GetFirstLocationUnitByCountryId(int countryId);
}