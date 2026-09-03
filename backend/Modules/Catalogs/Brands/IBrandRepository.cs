public interface IBrandRepository
    : IBaseRepository<Brand>
{
    Task<PagedResult<BrandResponseDto>>
        GetAllBrands(QueryBrandDto dto);

    Task<Brand?> GetBrandByIdAsync(int id);

    Task<bool> BrandNameExistsAsync(
        string name,
        int? excludeBrandId = null);
}