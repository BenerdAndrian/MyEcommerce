public interface ILocationService
{
    Task<List<CountryDto>> GetAllCountriesAsync();
    Task<List<FirstUnitLocationDto>> Get1stLocations(int countryId);
    Task<List<SecondUnitLocationDto>> Get2ndLocations(int countryId,int firstUnitId);
}