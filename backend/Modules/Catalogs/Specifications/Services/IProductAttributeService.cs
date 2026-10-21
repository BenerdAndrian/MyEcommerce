public interface IProductAttributeService
{
    Task<ProductAttributeResponseDto> CreateAsync(
        int productId,
        CreateProductAttributeDto dto);

    Task<List<ProductAttributeResponseDto>>
        GetByProductIdAsync(int productId);

    Task<ProductAttributeResponseDto>
        GetByIdAsync(int productId, int id);

    Task<ProductAttributeResponseDto> UpdateAsync(int productId, int id, UpdateAttributeValueDto dto);

    Task DeleteAsync(int productId, int id);
}