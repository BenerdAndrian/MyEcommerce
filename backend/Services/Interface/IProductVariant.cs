public interface IProductVariantService
{
    Task<ProductVariantResponseDto> CreateAsync(
        int productId,
        CreateProductVariantDto dto);

    Task<List<ProductVariantResponseDto>> GetByProductIdAsync(
        int productId);

    Task<ProductVariantResponseDto> GetByIdAsync(
        int id);

    Task<ProductVariantResponseDto> UpdateAsync(
        int id,
        UpdateProductVariantDto dto);

    Task DeleteAsync(int id);
}