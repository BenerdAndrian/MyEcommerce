using ef;
using es;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

public class ProductService : IProductService
{
    private readonly IProductRepository _ProductRepository;
    private readonly IUnitOfWork _unitOfWork;
    public ProductService(IProductRepository productRepository, IUnitOfWork unitOfWork)
    {
        _ProductRepository = productRepository;
        _unitOfWork = unitOfWork;
    }

   

    public async Task<List<ProductResponseDto>> GetAllProducts()
    {
        var products = await _ProductRepository.GetAllAsync(x=>x.Include(p=>p.ProductImages).Include(x=>x.ProductVariants).ThenInclude(x=>x.Stock));
       

        Console.WriteLine($"PRODUCT COUNT: {products.Count}");

        var result = products.Select(product => new ProductResponseDto
        {
            ProductID = product.Id,
            PrimaryImageUrl = product.ProductImages.FirstOrDefault(x=>x.IsPrimary)?.ImageUrl,
            MaxPrice = product.ProductVariants.Max(x=>x.Price),
            MinPrice = product.ProductVariants.Min(x=>x.Price),
            ProductName = product.ProductName,
            CategoryID = product.CategoryID,
            Description = product.Description,
            SoldQuantity = product.ProductVariants.Sum(x=>x.SoldQuantity),
            onStock = product.ProductVariants.Any(x=>x.Stock.Any(s=>s.Available > 1))
        }).ToList();

        Console.WriteLine($"DTO COUNT: {result.Count}");

        return result;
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

        await _ProductRepository.AddAsync(product);
        await _unitOfWork.SaveChangesAsync();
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

        var product = await _ProductRepository.GetByIDAsync(id);
        if (product == null) throw new NotFoundException("product không có thật.");

        return new ProductResponseDto
        {
            ProductID = product.ProductID,
            ProductName = product.ProductName,
            CategoryID = product.CategoryID,
            Description = product.Description
        };

    }

    public async Task<ProductResponseDto> UpdateProduct(
    int id,
    UpdateProductDto updateProductDto)
    {
        var product = await _ProductRepository.GetByIDAsync(id);

        if (product == null)
            throw new NotFoundException(
                "product không tồn tại trong db."
            );

        product.ProductName = updateProductDto.ProductName;
        product.Description = updateProductDto.Description;
        product.CategoryID = updateProductDto.CategoryID;

        await _unitOfWork.SaveChangesAsync();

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

        var isProductExist = await _ProductRepository.ExistsAsync(id);
        if (!isProductExist) throw new NotFoundException("product không tồn tại trong db.");
        await _ProductRepository.DeleteByIdAsync(id);
        await _unitOfWork.SaveChangesAsync();
    }
}