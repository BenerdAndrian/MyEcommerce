using ef;
using es;
using Microsoft.AspNetCore.Http.HttpResults;

public class ProductService : IProductService
{
    private readonly ProductRepository _ProductRepository;
    public ProductService(ProductRepository productRepository)
    {
        _ProductRepository = productRepository;
    }

    public async Task<List<ProductResponseDto>> GetAllProducts()
    {
        var products = await _ProductRepository.GetAllProducts();
        return products.Select(product => new ProductResponseDto
        {
            ProductID = product.ProductID,
            ProductName = product.ProductName,
           CategoryID = product.CategoryID,
            Description = product.Description
        }).ToList();
    }

    public async Task<ProductResponseDto> CreateProduct(CreateProductDto createProductDto)
    {
        //mapping DTO -> Entity
        var product = new Product
        {
            ProductName = createProductDto.ProductName,
            Description = createProductDto.Description,
            CategoryID = createProductDto.CategoryID
        };

        await _ProductRepository.CreateProduct(product);

        return new ProductResponseDto
        {
           ProductID = product.ProductID,
           ProductName = product.ProductName,
           Description = product.Description,
           CategoryID = product.CategoryID
        };

    }

    public async Task<ProductResponseDto> GetProductById(int id)
    {

        var product = await _ProductRepository.GetProductById(id);
        if (product == null) throw new NotFoundException("product không có thật.");

         return new ProductResponseDto
        {
           ProductID = product.ProductID,
           ProductName = product.ProductName,
           CategoryID = product.CategoryID,
           Description = product.Description
        };

    }

    public async Task<ProductResponseDto> UpdateProduct(int id, UpdateProductDto updateProductDto)
    {
        //mapping DTO -> Entity
         var product = new Product
        {
            ProductID = id,
            ProductName = updateProductDto.ProductName,
            Description = updateProductDto.Description,
            CategoryID = updateProductDto.CategoryID
        };

        var isProductExist = await _ProductRepository.IsProductExist(id);
        if (!isProductExist) throw new NotFoundException("product không tồn tại trong db.");
        await _ProductRepository.UpdateProduct(product);

         return new ProductResponseDto
        {
           ProductID = product.ProductID,
           ProductName = product.ProductName,
           CategoryID = product.CategoryID,
           Description = product.Description
        };

    }

    public async Task DeleteProductById(int id)
    {

        var isProductExist = await _ProductRepository.IsProductExist(id);
        if (!isProductExist) throw new NotFoundException("product không tồn tại trong db.");
        await _ProductRepository.DeleteProduct(id);

    }
}