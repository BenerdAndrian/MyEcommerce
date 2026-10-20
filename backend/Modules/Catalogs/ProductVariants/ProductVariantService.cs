using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AutoMapper;
using es.Controllers;
using StackExchange.Redis;

public class ProductVariantService : IProductVariantService
{
    private readonly IProductRepository _productRepository;
    private readonly IProductVariantRepository _productVariantRepository;
    private readonly IOptionValueRepository _optionValueRepository;
    private readonly IProductOptionRepository _ProductOptionRepository;
    private readonly IInventoryService _inventoryService;
    private readonly IProductVariantValueRepository _productVariantValueRepository;
    private readonly IStockRepository _stockRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public ProductVariantService(
        IInventoryService inventoryService,
        IProductRepository productRepository,
        IStockRepository stockRepository,
        IProductVariantRepository productVariantRepository,
        IOptionValueRepository optionValueRepository,
        IProductVariantValueRepository productVariantValueRepository,
        IProductOptionRepository ProductOptionRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
        _productRepository = productRepository;
        _inventoryService = inventoryService;
        _stockRepository = stockRepository;
        _ProductOptionRepository = ProductOptionRepository;
        _productVariantValueRepository = productVariantValueRepository;
        _productVariantRepository = productVariantRepository;
        _optionValueRepository = optionValueRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<GetProductVariantResponseDto> CreateAsync(
        int id,
        CreateProductVariantDto dto)
    {
        // 1. Check Product
        var product = await _productRepository
            .GetByIdAsync(id);
        if (product == null)
            throw new NotFoundException(
                "Không tìm thấy Product.");

        // 2. Check SKU (duy nhất toàn hệ thống; tham số đầu là variant được loại trừ — tạo mới thì không có.
        //    Trước đây truyền productId: variant có Id trùng productId bị bỏ qua → SKU trùng lọt qua)
        var skuExists = await _productVariantRepository
            .ExistsSkuAsync(0, dto.SKU);
        if (skuExists)
            throw new BadRequestException(
                "SKU đã tồn tại.");
        // 3. Check OptionValue
        var optionValues = await _optionValueRepository.GetByIdsAsync(dto.OptionValueIDs);
        if (optionValues.Count != dto.OptionValueIDs.Count)
            throw new NotFoundException(
                "Một hoặc nhiều OptionValue không tồn tại.");
        // 4. Check OptionValue thuộc Product
        foreach (var optionValue in optionValues)
        {
            if (optionValue.ProductOptions.ProductID != id)
            {
                throw new BadRequestException(
                    "OptionValue không thuộc Product này.");
            }
        }

        // 5. Một variant không được có
        //    nhiều value thuộc cùng một option
        var duplicatedOptions = optionValues
            .GroupBy(x => x.ProductOptionID)
            .Any(x => x.Count() > 1);

        if (duplicatedOptions)
        {
            throw new BadRequestException(
                "Một Variant không thể có nhiều Value của cùng một Option.");
        }

        // 6. Tạo ProductVariant
        // var variant = new ProductVariants
        // {
        //     ProductID = productId,
        //     SKU = dto.SKU,
        //     Price = dto.Price
        // };
        var productVariants = _mapper.Map<ProductVariants>(dto);
        productVariants.ProductID = id;

        // 7. Tạo ProductVariantValue
        foreach (var optionValue in optionValues)
        {
            productVariants.ProductVariantValues.Add(
                new ProductVariantValue
                {
                    OptionValueID = optionValue.Id,
                
                });
        }
        // 8. Add
        await _productVariantRepository.AddAsync(productVariants);
        // 9. Save
        await _unitOfWork.SaveChangesAsync();
        // 10. Response
        return _mapper.Map<GetProductVariantResponseDto>(productVariants);
        
    }

    public async Task<List<GetProductVariantResponseDto>>
    GetByProductIdAsync(int productId)
    {
        var product = await _productRepository
            .GetByIdAsync(productId);

        if (product == null)
            throw new NotFoundException(
                "Không tìm thấy Product.");

        var variants = await _productVariantRepository
            .GetByProductIdAsync(productId);
        
        return variants.Select(variant =>
            new GetProductVariantResponseDto
            {
                ProductVariantID = variant.Id,
                ProductID = variant.ProductID,
                SKU = variant.SKU,
                Price = variant.Price,

                OptionValues = variant.ProductVariantValues
                    .Select(x => x.OptionValue.Id)
                    .ToList()
            })
            .ToList();
    }

    public async Task<GetProductVariantOptionValueResponseDto>
    GetProductVariantDetailByProductId(int ProductVariantId)
    {
        var variant = await _productVariantRepository
            .GetByIdAsync(ProductVariantId);

        if (variant == null)
            throw new NotFoundException(
                "Không tìm thấy ProductVariant.");
        //tính tổng available quantity của mọi warehouse(sau này phát triển thêm chỉ tính quantity tổng của các warehouse gần khách hàng user, tính tổng các kho này sẽ dùng cho thống kê dashboard)
       
        var totalAvailableQuantity = await _inventoryService.GetTotalAvailableQuantityFromAllWarehousesAsync(variant.Id);
        var product = await _productRepository.GetByIdAsync(variant.ProductID);
        if (product == null) throw new NotFoundException("productVariant thuộc về một product không có thật.");
        var a = await _productVariantValueRepository.GetByProductVariantIdAsync(variant.Id);
        var OptionValueIds = a.Select(x => x.OptionValueID).ToList();
        var OptionValues = await _optionValueRepository.GetByIdsAsync(OptionValueIds);
        var optionIds = OptionValues.Select(x => x.ProductOptionID).ToList();
        var productOptions = await _ProductOptionRepository.GetProductOptionByIdsAsync(optionIds);
        //trường hợp này nên viết thủ công vì có khá nhiều logic, tác hợp dữ liệu ko đơn thuần là entity->DTO 1-1
        return new GetProductVariantOptionValueResponseDto
        {
            ProductId = variant.ProductID,
            ProductName = product.ProductName,
            TotalAvailableQuantity = totalAvailableQuantity,
            OptionValues = OptionValues.Select(x => new OptionValueDto
            {
                OptionValueID = x.Id,
                OptionName = productOptions
            .FirstOrDefault(u => u.Id == x.ProductOptionID)
            ?.OptionName,
                OptionValueName = x.Value,
            }).ToList()
        };

    }

    public async Task<GetProductVariantResponseDto> UpdateAsync(
      int id,
      UpdateProductVariantDto dto)
    {
        // 1. Get variant
        var variant = await _productVariantRepository
            .GetByIdWithValuesAsync(id);

        if (variant == null)
            throw new NotFoundException(
                "Không tìm thấy ProductVariant.");

        //ktra xem có sản phẩm nào khác đã dùng sku này ko
        var SkuExist = await _productVariantRepository.ExistsSkuAsync(id, dto.SKU);
        if (SkuExist) throw new BadRequestException("SKU đã được sản phẩm khác dùng.");
        // 3. Get OptionValue
        var optionValueIds = dto.OptionValueIDs.Distinct().ToList();
        var OptionValues = await _optionValueRepository.GetByIdWithProductOptionsAsync(optionValueIds);
        if(OptionValues.Count != dto.OptionValueIDs.Count) throw new BadRequestException("Một hoặc nhiều OptionValue đang không valid.");
        if(OptionValues.Any(x=>x.ProductOptions.ProductID != variant.ProductID)) throw new BadRequestException("Một hoặc một vài OptionValue không thuộc product.");

        // 5. Check duplicate Option
        var duplicatedOptions = OptionValues
            .GroupBy(x => x.ProductOptionID)
            .Any(x => x.Count() > 1);

        if (duplicatedOptions)
        {
            throw new BadRequestException(
                "Một Variant không thể có nhiều Value của cùng một Option.");
        }
        // 6. Update thông tin
        variant.SKU = dto.SKU;
        variant.Price = dto.Price;
        variant.SoldQuantity = dto.SoldQuantity;

       
        // 8. Thêm ProductVariantValue mới
        variant.ProductVariantValues.Clear();
        variant.ProductVariantValues = OptionValues.Select(
            x=> new ProductVariantValue
            {
                OptionValueID = x.Id
            }
        ).ToList();

        // 9. Update
        await _productVariantRepository.UpdateAsync(variant);

        // 10. Save
        await _unitOfWork.SaveChangesAsync();
        return _mapper.Map<GetProductVariantResponseDto>(variant);
    }

    // Ngừng bán / mở bán lại 1 variant (s15; trước không có cách nào tắt variant ngoài xóa).
    // Ngừng bán: không thêm giỏ / checkout / đặt được (ProductAvailability); đơn đã đặt không bị ảnh hưởng.
    public async Task SetActiveAsync(int id, bool isActive)
    {
        var variant = await _productVariantRepository.GetByIdAsync(id)
            ?? throw new NotFoundException("Không tìm thấy ProductVariant.");

        variant.IsActive = isActive;
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id)
    {
        var variant = await _productVariantRepository
            .GetByIdAsync(id);

        if (variant == null)
            throw new NotFoundException(
                "Không tìm thấy ProductVariant.");

        // Đã có order/tồn/giỏ hàng: khóa ngoại chặn xóa cứng → 409, admin ngừng bán thay vì xóa

        await _productVariantRepository.DeleteByIdAsync(variant.Id);

        await DbConstraintErrors.SaveDeletionAsync(_unitOfWork, "Biến thể đã có đơn hàng, tồn kho, giỏ hàng hoặc dữ liệu liên quan, không thể xóa. Hãy ngừng bán biến thể (IsActive = false) thay vì xóa.");
    }

public async Task<List<CheckoutProductUpdate>>
    GetCheckoutProductUpdatesAsync(
        List<int> productVariantIds)
{
    var productVariants =
        await _productVariantRepository
            .GetAllProductVariantByIdsAsync(productVariantIds);

    return productVariants
        .Select(x => new CheckoutProductUpdate
        {
            ProductId = x.ProductID,
            ProductVariantId = x.Id,
            ProductName = x.Product.ProductName,
            SKU = x.SKU,
            UnitPrice = x.Price,
            IsRequiredSeparateParcel =
                x.IsRequiredSeparateParcel,
            OptionValues = x.ProductVariantValues
                .Select(v => new OptionValueDto
                {
                    OptionId = v.OptionValue.ProductOptions.Id,
                    OptionValueID = v.OptionValueID,
                    OptionName = v.OptionValue.ProductOptions.OptionName,
                    OptionValueName = v.OptionValue.Value
                })
                .ToList()
        })
        .ToList();
}

}