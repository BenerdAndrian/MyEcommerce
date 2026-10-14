using es;

public interface ICountriesRepository : IBaseRepository<Countries>
{
    // Tra theo tên (snapshot địa chỉ after-sale chỉ lưu CountryName)
    Task<Countries?> GetByNameAsync(string countryName);
}
