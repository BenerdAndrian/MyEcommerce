public interface IProductVariantService
{
    Task<GetProductVariantResponseDto> CreateAsync(
        int productId,
        CreateProductVariantDto dto);

    Task<List<GetProductVariantResponseDto>> GetByProductIdAsync(
        int productId);

    Task<GetProductVariantOptionValueResponseDto> GetProductVariantDetailByProductId(
        int productVariantId);

    Task<GetProductVariantResponseDto> UpdateAsync(
        int id,
        UpdateProductVariantDto dto);

    Task DeleteAsync(int id);

    Task SetActiveAsync(int id, bool isActive);

    // Đổi danh mục: mọi phiên bản (kể cả ngừng bán) phải có thông số bắt buộc cấp phiên bản của danh mục mới → 400 nêu phiên bản thiếu
    Task EnsureRequiredSpecsForCategoryAsync(int productId, int categoryId);
}
