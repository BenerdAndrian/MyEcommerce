using ef;
using es;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

public class ProductService : IProductService
{
    private readonly IProductRepository _ProductRepository;
    private readonly IBaseRepository<Brand> _brandRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IProductVariantService _productVariantService;
    private readonly IProductAttributeService _productAttributeService;
    private readonly IProductOptionService _productOptionService;
    private readonly IOptionTemplateService _templates;
    private readonly IUnitOfWork _unitOfWork;
    public ProductService(
        IProductRepository productRepository,
        IBaseRepository<Brand> brandRepository,
        ICurrentUserService currentUserService,
        IProductVariantService productVariantService,
        IProductAttributeService productAttributeService,
        IProductOptionService productOptionService,
        IOptionTemplateService templates,
        IUnitOfWork unitOfWork)
    {
        _productOptionService = productOptionService;
        _templates = templates;
        _productAttributeService = productAttributeService;
        _productVariantService = productVariantService;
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
        if (ProductStockTrackingRules.Validate(createProductDto.ProductType, createProductDto.StockTracking) is { } trackingError)
            throw new BadRequestException(trackingError);
        if (!ProductStockTrackingRules.TracksOwnStock(createProductDto.StockTracking) && createProductDto.InitialStocks.Count > 0)
            throw new BadRequestException(ProductStockTrackingRules.NoOwnStockMessage);

        // Sản phẩm không tùy chọn bán qua 1 variant mặc định → cần giá ngay; có tùy chọn thì giá/tồn nhập theo từng variant
        if (createProductDto.HasOptions)
        {
            if (createProductDto.Price != null || !string.IsNullOrWhiteSpace(createProductDto.Sku)
                || !string.IsNullOrWhiteSpace(createProductDto.Barcode) || createProductDto.InitialStocks.Count > 0
                || (createProductDto.VariantAttributes?.Count ?? 0) > 0)
                throw new BadRequestException("Sản phẩm có tùy chọn: giá, SKU, mã vạch, tồn kho và thông số phiên bản nhập theo từng biến thể.");
        }
        else if (createProductDto.Price == null)
        {
            throw new BadRequestException("Sản phẩm không có tùy chọn cần giá bán (hệ thống tạo biến thể mặc định để bán).");
        }

        var options = createProductDto.Options ?? [];
        var attributes = createProductDto.Attributes ?? [];
        if (options.Count > 0 && !createProductDto.HasOptions)
            throw new BadRequestException("Gửi tùy chọn thì sản phẩm phải là loại có tùy chọn (hasOptions = true).");

        // Thông số bắt buộc của danh mục (cấp sản phẩm) phải có ngay khi tạo
        await EnsureRequiredCategoryAttributesAsync(createProductDto.CategoryID, attributes.Select(a => a.AttributeId));

        //mapping DTO -> Entity
        var product = new Product
        {
            ProductName = createProductDto.ProductName,
            Description = createProductDto.Description,
            CategoryID = createProductDto.CategoryID,
            BrandId = createProductDto.BrandId,
            ProductType = createProductDto.ProductType,
            StockTracking = createProductDto.StockTracking,
            ChangeOfMindReturnable = createProductDto.ChangeOfMindReturnable,
            IsActive = createProductDto.IsActive
        };

        // Sản phẩm + variant mặc định (+ tồn ban đầu) cùng thành công hoặc cùng hủy
        await _unitOfWork.BeginTransactionAsync();
        int? defaultVariantId = null;

        try
        {
            await _ProductRepository.AddAsync(product);
            await _unitOfWork.SaveChangesAsync();

            foreach (var option in options)
                await _productOptionService.CreateProductOption(product.Id, option);
            foreach (var attribute in attributes)
                await _productAttributeService.CreateAsync(product.Id, attribute);

            if (!createProductDto.HasOptions)
            {
                var variant = await _productVariantService.CreateAsync(product.Id, new CreateProductVariantDto
                {
                    SKU = createProductDto.Sku,
                    Barcode = createProductDto.Barcode,
                    Price = createProductDto.Price!.Value,
                    OptionValueIDs = [],
                    InitialStocks = createProductDto.InitialStocks,
                    Attributes = createProductDto.VariantAttributes ?? []
                });
                defaultVariantId = variant.ProductVariantID;
            }

            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }

        var result = ToDto(product, sellableOnly: false);
        result.DefaultVariantId = defaultVariantId;
        return result;
    }

    public async Task<ProductResponseDto> GetProductById(int id)
    {
        var sellableOnly = SellableOnly;
        var product = (await _ProductRepository.GetForListingAsync([id])).FirstOrDefault();

        // Sản phẩm ngừng bán / chỉ làm quà / nguyên liệu: khách nhận 404 như không tồn tại
        if (product == null || (sellableOnly && (!product.IsActive || !ProductAvailability.IsSaleType(product.ProductType))))
            throw new NotFoundException("product không có thật.");

        var dto = ToDto(product, sellableOnly);
        dto.Attributes = await _productAttributeService.GetByProductIdAsync(id);
        return dto;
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

        // Đổi danh mục: danh mục phải tồn tại (404, s15n) và sản phẩm phải đã có thông số bắt buộc của danh mục mới
        // (cùng luật như lúc tạo; user duyệt 2026-10-22). Admin thêm thông số trước rồi đổi danh mục.
        if (updateProductDto.CategoryID != product.CategoryID)
        {
            var current = await _productAttributeService.GetByProductIdAsync(id);
            await EnsureRequiredCategoryAttributesAsync(updateProductDto.CategoryID, current.Select(a => a.AttributeId));
            await _productVariantService.EnsureRequiredSpecsForCategoryAsync(id, updateProductDto.CategoryID);
        }

        product.ProductName = updateProductDto.ProductName;
        product.Description = updateProductDto.Description;
        product.CategoryID = updateProductDto.CategoryID;
        product.BrandId = updateProductDto.BrandId;
        var type = updateProductDto.ProductType ?? product.ProductType;
        var tracking = updateProductDto.StockTracking ?? product.StockTracking;
        if (ProductStockTrackingRules.Validate(type, tracking) is { } trackingError)
            throw new BadRequestException(trackingError);
        // Tồn đang có không được "biến mất" khi sản phẩm thôi có tồn riêng
        if (!ProductStockTrackingRules.TracksOwnStock(tracking) && ProductStockTrackingRules.TracksOwnStock(product)
            && await _ProductRepository.HasStockAsync(id))
            throw new ConflictException(ProductStockTrackingRules.HasStockMessage);
        product.ProductType = type;
        product.StockTracking = tracking;
        if (updateProductDto.ChangeOfMindReturnable != null)
            product.ChangeOfMindReturnable = updateProductDto.ChangeOfMindReturnable.Value;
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

        // Nạp kèm option/option value để EF xóa kèm (trước s15d: sản phẩm có option luôn 409)
        var product = await _ProductRepository.GetForDeletionAsync(id)
            ?? throw new NotFoundException("product không tồn tại trong db.");
        _ProductRepository.DeleteWithVariants(product);
        await DbConstraintErrors.SaveDeletionAsync(_unitOfWork, "Sản phẩm đã có đơn hàng, tồn kho hoặc dữ liệu liên quan, không thể xóa. Hãy ngừng bán sản phẩm (PATCH api/Product/{id}/deactivate) thay vì xóa.");
    }

    // Tạo và đổi danh mục: luật ở IOptionTemplateService.MissingRequiredAttributesAsync
    private async Task EnsureRequiredCategoryAttributesAsync(int categoryId, IEnumerable<int> attributeIds)
    {
        var missing = await _templates.MissingRequiredAttributesAsync(categoryId, attributeIds);
        if (missing.Count > 0)
            throw new BadRequestException($"Thiếu thông số bắt buộc của danh mục: {string.Join(", ", missing)}.");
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
            ProductType = product.ProductType,
            StockTracking = product.StockTracking,
            ChangeOfMindReturnable = product.ChangeOfMindReturnable
        };
    }
}
