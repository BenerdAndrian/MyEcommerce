using ef;
using es;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

public class ProductService : IProductService
{
    private readonly IProductRepository _ProductRepository;
    private readonly IBaseRepository<Brand> _brandRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUnitOfWork _unitOfWork;
    public ProductService(
        IProductRepository productRepository,
        IBaseRepository<Brand> brandRepository,
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork)
    {
        _ProductRepository = productRepository;
        _brandRepository = brandRepository;
        _currentUserService = currentUserService;
        _unitOfWork = unitOfWork;
    }

    // Khách/ẩn danh chỉ thấy sản phẩm đang bán; Admin thấy tất cả (lọc thêm IsActive/ProductType)
    private bool SellableOnly => !_currentUserService.IsInRole("Admin");

    // Danh sách 2 bước (s15): SQL lọc + sắp + phân trang lấy Id → nạp ảnh/variant/tồn của đúng trang đó.
    // Trước: đọc cả bảng kèm mọi variant + tồn kho trong 1 response.
    public async Task<PagedResult<ProductResponseDto>> GetProductsAsync(ProductQueryDto request)
    {
        var sellableOnly = SellableOnly;
        var page = await _ProductRepository.QueryProductPageAsync(request, sellableOnly);
        var ids = page.Items.Select(x => x.Id).ToList();
        var products = (await _ProductRepository.GetForListingAsync(ids)).ToDictionary(x => x.Id);

        return new PagedResult<ProductResponseDto>
        {
            Items = ids.Where(products.ContainsKey).Select(id => ToDto(products[id], sellableOnly)).ToList(),
            CurrentPage = page.CurrentPage,
            PageSize = page.PageSize,
            TotalItems = page.TotalItems,
            TotalPages = page.TotalPages
        };
    }

    public async Task<ProductResponseDto> CreateProduct(CreateProductDto createProductDto)
    {
        await EnsureBrandExistsAsync(createProductDto.BrandId);

        //mapping DTO -> Entity
        var product = new Product
        {
            ProductName = createProductDto.ProductName,
            Description = createProductDto.Description,
            CategoryID = createProductDto.CategoryID,
            BrandId = createProductDto.BrandId,
            ProductType = createProductDto.ProductType,
            IsActive = createProductDto.IsActive
        };

        await _ProductRepository.AddAsync(product);
        await _unitOfWork.SaveChangesAsync();
        return ToDto(product, sellableOnly: false);
    }

    public async Task<ProductResponseDto> GetProductById(int id)
    {
        var sellableOnly = SellableOnly;
        var product = (await _ProductRepository.GetForListingAsync([id])).FirstOrDefault();

        // Sản phẩm ngừng bán: khách nhận 404 như không tồn tại
        if (product == null || (sellableOnly && !product.IsActive))
            throw new NotFoundException("product không có thật.");

        return ToDto(product, sellableOnly);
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

        await EnsureBrandExistsAsync(updateProductDto.BrandId);

        product.ProductName = updateProductDto.ProductName;
        product.Description = updateProductDto.Description;
        product.CategoryID = updateProductDto.CategoryID;
        product.BrandId = updateProductDto.BrandId;
        if (updateProductDto.ProductType != null)
            product.ProductType = updateProductDto.ProductType.Value;
        if (updateProductDto.IsActive != null)
            product.IsActive = updateProductDto.IsActive.Value;

        await _unitOfWork.SaveChangesAsync();

        return ToDto(product, sellableOnly: false);
    }

    // Ngừng bán / mở bán lại: ngừng bán thì khách không thấy, không thêm giỏ/checkout/đặt được (ProductAvailability)
    public async Task SetProductActiveAsync(int id, bool isActive)
    {
        var product = await _ProductRepository.GetByIdAsync(id)
            ?? throw new NotFoundException("product không tồn tại trong db.");

        product.IsActive = isActive;
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task DeleteProductById(int id)
    {

        var isProductExist = await _ProductRepository.ExistsAsync(id);
        if (!isProductExist) throw new NotFoundException("product không tồn tại trong db.");
        await _ProductRepository.DeleteByIdAsync(id);
        await DbConstraintErrors.SaveDeletionAsync(_unitOfWork, "Sản phẩm đã có đơn hàng, tồn kho hoặc dữ liệu liên quan, không thể xóa. Hãy ngừng bán sản phẩm (PATCH api/Product/{id}/deactivate) thay vì xóa.");
    }

    private async Task EnsureBrandExistsAsync(int? brandId)
    {
        if (brandId != null && await _brandRepository.GetByIdAsync(brandId.Value) == null)
            throw new BadRequestException("Thương hiệu không tồn tại.");
    }

    // Giá/tồn của khách chỉ tính variant đang bán; ảnh đại diện = ảnh chung (chính trước) rồi ảnh variant
    private static ProductResponseDto ToDto(Product product, bool sellableOnly)
    {
        var variants = (product.ProductVariants ?? [])
            .Where(x => !sellableOnly || x.IsActive)
            .ToList();
        var images = product.ProductImages ?? [];

        return new ProductResponseDto
        {
            ProductID = product.Id,
            PrimaryImageUrl = images
                .OrderBy(x => x.ProductVariantID != null)
                .ThenByDescending(x => x.IsPrimary)
                .ThenBy(x => x.DisplayOrder)
                .Select(x => x.ImageUrl)
                .FirstOrDefault(),
            // Sản phẩm chưa có variant: giá 0, hết hàng (trước đây Max/Min trên tập rỗng → cả danh sách 500)
            MaxPrice = variants.Select(x => x.Price).DefaultIfEmpty(0m).Max(),
            MinPrice = variants.Select(x => x.Price).DefaultIfEmpty(0m).Min(),
            ProductName = product.ProductName,
            CategoryID = product.CategoryID,
            BrandId = product.BrandId,
            Description = product.Description,
            SoldQuantity = variants.Sum(x => x.SoldQuantity),
            // Còn hàng = có ít nhất 1 đơn vị bán được (trước đây > 1: còn đúng 1 cái bị báo hết hàng)
            onStock = variants.Any(x => (x.Stock ?? []).Any(s => s.Available > 0)),
            IsActive = product.IsActive,
            ProductType = product.ProductType
        };
    }
}
