public interface IProductOptionService
{
    public Task<List<ProductOptionResponseDto>> GetProductOptions(int productID);

    public Task<ProductOptionResponseDto> CreateProductOption(int ProductID, CreateProductOptionDto dto);
    public Task<ProductOptionResponseDto> UpdateProductOption(int productOptionID, UpdateProductOptionDto dto);

    public Task DeleteProductOption(int productOptionID);
}