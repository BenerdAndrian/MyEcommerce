using System.Runtime.CompilerServices;
using AutoMapper;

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
        System.Console.WriteLine("tạo variant");
        // 1. Check Product
        var product = await _productRepository
            .GetByIDAsync(id);
        System.Console.WriteLine($"product: {product.ProductName}");
        if (product == null)
            throw new NotFoundException(
                "Không tìm thấy Product.");

        // 2. Check SKU
        var skuExists = await _productVariantRepository
            .ExistsSkuAsync(id, dto.SKU);
        System.Console.WriteLine("sku check");
        if (skuExists)
            throw new BadRequestException(
                "SKU đã tồn tại.");
        System.Console.WriteLine("sku chưa tồn tại");
        // 3. Check OptionValue
        var optionValues = await _optionValueRepository.GetByIdsAsync(dto.OptionValueIDs);
        System.Console.WriteLine($"check option value count {optionValues}");
        if (optionValues.Count != dto.OptionValueIDs.Count)
            throw new NotFoundException(
                "Một hoặc nhiều OptionValue không tồn tại.");
        System.Console.WriteLine("check xong gòi");
        // 4. Check OptionValue thuộc Product
        foreach (var optionValue in optionValues)
        {
            System.Console.WriteLine("optionValue: " + optionValue.OptionValueID + optionValue.ProductOptionID);
            System.Console.WriteLine($"thử: {optionValue.ProductOptions}");
            if (optionValue.ProductOptions.ProductID != id)
            {
                System.Console.WriteLine("hả");
                throw new BadRequestException(
                    "OptionValue không thuộc Product này.");
            }
            System.Console.WriteLine("xong cffe");
        }
        System.Console.WriteLine("kiểm tra duplicated");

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
                    OptionValueID = optionValue.OptionValueID,
                
                });
        }
         System.Console.WriteLine("góc tối");
        // 8. Add
        await _productVariantRepository.AddAsync(productVariants);
         System.Console.WriteLine("góc tối1");
        // 9. Save
        await _unitOfWork.SaveChangesAsync();
         System.Console.WriteLine("góc tối2");
        // 10. Response
        return _mapper.Map<GetProductVariantResponseDto>(productVariants);
        
    }

    public async Task<List<GetProductVariantResponseDto>>
    GetByProductIdAsync(int productId)
    {
        var product = await _productRepository
            .GetByIDAsync(productId);

        if (product == null)
            throw new NotFoundException(
                "Không tìm thấy Product.");

        var variants = await _productVariantRepository
            .GetByProductIdAsync(productId);
        
        return variants.Select(variant =>
            new GetProductVariantResponseDto
            {
                ProductVariantID = variant.ProductVariantID,
                ProductID = variant.ProductID,
                SKU = variant.SKU,
                Price = variant.Price,

                OptionValues = variant.ProductVariantValues
                    .Select(x => x.OptionValue.OptionValueID)
                    .ToList()
            })
            .ToList();
    }

    public async Task<GetProductVariantOptionValueResponseDto>
    GetProductVariantDetailByProductId(int ProductVariantId)
    {
        var variant = await _productVariantRepository
            .GetByIDAsync(ProductVariantId);

        if (variant == null)
            throw new NotFoundException(
                "Không tìm thấy ProductVariant.");
        //tính tổng available quantity của mọi warehouse(sau này phát triển thêm chỉ tính quantity tổng của các warehouse gần khách hàng user, tính tổng các kho này sẽ dùng cho thống kê dashboard)
       
        var totalAvailableQuantity = await _inventoryService.GetTotalAvailableQuantityFromAllWarehousesAsync(variant.ProductVariantID);
        var product = await _productRepository.GetByIDAsync(variant.ProductID);
        if (product == null) throw new NotFoundException("productVariant thuộc về một product không có thật.");
        var a = await _productVariantValueRepository.GetByProductVariantIdAsync(variant.ProductVariantID);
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
                OptionValueID = x.OptionValueID,
                OptionName = productOptions
            .FirstOrDefault(u => u.ProductOptionID == x.ProductOptionID)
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
        System.Console.WriteLine($"spotlineg {SkuExist}");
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
        System.Console.WriteLine("hehe");
        // 6. Update thông tin
        variant.SKU = dto.SKU;
        variant.Price = dto.Price;
        variant.SoldQuantity = dto.SoldQuantity;

       
        // 8. Thêm ProductVariantValue mới
        variant.ProductVariantValues.Clear();
        variant.ProductVariantValues = OptionValues.Select(
            x=> new ProductVariantValue
            {
                OptionValueID = x.OptionValueID
            }
        ).ToList();

        // 9. Update
        await _productVariantRepository.UpdateAsync(variant);

        // 10. Save
        await _unitOfWork.SaveChangesAsync();
        return _mapper.Map<GetProductVariantResponseDto>(variant);
    }

    public async Task DeleteAsync(int id)
    {
        var variant = await _productVariantRepository
            .GetByIDAsync(id);

        if (variant == null)
            throw new NotFoundException(
                "Không tìm thấy ProductVariant.");

        // TODO:
        // Kiểm tra variant có đang được Order sử dụng không.
        // Nếu đã có order thì KHÔNG nên xóa cứng.

        await _productVariantRepository.DeleteByIdAsync(variant.ProductVariantID);

        await _unitOfWork.SaveChangesAsync();
    }
}