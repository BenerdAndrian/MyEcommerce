public interface IProductService
{
    public Task<PagedResult<ProductResponseDto>> GetProductsAsync(ProductQueryDto request);
    public Task SetProductActiveAsync(int id, bool isActive);

    public Task<ProductResponseDto> GetProductById(int id);
    public Task<ProductResponseDto> CreateProduct(CreateProductDto createProductDto);
    public Task<ProductResponseDto> UpdateProduct(int id, UpdateProductDto updateProductDto);

    public Task DeleteProductById(int id);

}

