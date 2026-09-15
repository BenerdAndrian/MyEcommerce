public interface IProductAttributeService
{
    Task<ProductAttributeResponseDto> CreateAsync(
        int productId,
        CreateProductAttributeDto dto);

    Task<List<ProductAttributeResponseDto>>
        GetByProductIdAsync(int productId);

    Task<ProductAttributeResponseDto>
        GetByIdAsync(int productId, int id);

    Task DeleteAsync(int productId, int id);
}