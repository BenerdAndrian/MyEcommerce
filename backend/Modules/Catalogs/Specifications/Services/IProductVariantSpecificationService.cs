public interface IProductVariantSpecificationService
{
    Task<ProductVariantSpecificationResponseDto> CreateAsync(
        int productVariantId,
        CreateProductVariantSpecificationDto dto);

    Task<List<ProductVariantSpecificationResponseDto>>
        GetByProductVariantIdAsync(int productVariantId);

    Task<ProductVariantSpecificationResponseDto>
        GetByIdAsync(int id);

    Task<ProductVariantSpecificationResponseDto> UpdateAsync(int id, UpdateAttributeValueDto dto);

    Task DeleteAsync(int id);
}