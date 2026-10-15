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
       


        var result = products.Select(product => new ProductResponseDto
        {
            ProductID = product.Id,
            PrimaryImageUrl = product.ProductImages.FirstOrDefault(x=>x.IsPrimary)?.ImageUrl,
            // Sản phẩm chưa có variant: giá 0, hết hàng (trước đây Max/Min trên tập rỗng → cả danh sách 500)
            MaxPrice = product.ProductVariants.Select(x=>x.Price).DefaultIfEmpty(0m).Max(),
            MinPrice = product.ProductVariants.Select(x=>x.Price).DefaultIfEmpty(0m).Min(),
            ProductName = product.ProductName,
            CategoryID = product.CategoryID,
            Description = product.Description,
            SoldQuantity = product.ProductVariants.Sum(x=>x.SoldQuantity),
            // Còn hàng = có ít nhất 1 đơn vị bán được (trước đây > 1: còn đúng 1 cái bị báo hết hàng)
            onStock = product.ProductVariants.Any(x=>x.Stock.Any(s=>s.Available > 0))
        }).ToList();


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
            ProductID = product.Id,
            ProductName = product.ProductName,
            Description = product.Description,
            CategoryID = product.CategoryID
        };

    }

    public async Task<ProductResponseDto> GetProductById(int id)
    {

        var product = await _ProductRepository.GetByIdAsync(id);
        if (product == null) throw new NotFoundException("product không có thật.");

        return new ProductResponseDto
        {
            ProductID = product.Id,
            ProductName = product.ProductName,
            CategoryID = product.CategoryID,
            Description = product.Description
        };

    }

    public async Task<ProductResponseDto> UpdateProduct(
    int id,
    UpdateProductDto updateProductDto)
    {
        var product = await _ProductRepository.GetByIdAsync(id);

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
            ProductID = product.Id,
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
        await DbConstraintErrors.SaveDeletionAsync(_unitOfWork, "Sản phẩm đã có đơn hàng, tồn kho hoặc dữ liệu liên quan, không thể xóa. Hãy ngừng bán sản phẩm (IsActive = false) thay vì xóa.");
    }
}