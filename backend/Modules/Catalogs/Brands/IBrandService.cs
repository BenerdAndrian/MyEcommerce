public interface IBrandService
{
    Task<PagedResult<BrandResponseDto>>
        GetAllBrands(QueryBrandDto dto);

    Task<BrandResponseDto>
        GetBrandByIdAsync(int id);

    Task<BrandResponseDto>
        CreateBrandAsync(CreateBrandDto dto);

    Task<BrandResponseDto>
        UpdateBrandAsync(
            int id,
            UpdateBrandDto dto);

    Task DeleteBrandAsync(int id);
}