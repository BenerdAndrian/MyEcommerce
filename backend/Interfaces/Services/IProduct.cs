public interface IProductService
{
    public Task<List<ProductResponseDto>> GetAllProducts();

    public Task<ProductResponseDto> GetProductById(int id);
    public Task<ProductResponseDto> CreateProduct(CreateProductDto createProductDto);
    public Task<ProductResponseDto> UpdateProduct(int id, UpdateProductDto updateProductDto);

    public Task DeleteProductById(int id);

}

