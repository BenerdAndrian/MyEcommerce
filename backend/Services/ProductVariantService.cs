public class ProductVariantService : IProductVariantService
{
    private readonly IProductRepository _productRepository;
    private readonly IProductVariantRepository _productVariantRepository;
    private readonly IOptionValueRepository _optionValueRepository;
    private readonly IUnitOfWork _unitOfWork;

    public ProductVariantService(
        IProductRepository productRepository,
        IProductVariantRepository productVariantRepository,
        IOptionValueRepository optionValueRepository,
        IUnitOfWork unitOfWork)
    {
        _productRepository = productRepository;
        _productVariantRepository = productVariantRepository;
        _optionValueRepository = optionValueRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<ProductVariantResponseDto> CreateAsync(
        int productId,
        CreateProductVariantDto dto)
    {
        // 1. Check Product
        var product = await _productRepository
            .GetByIDAsync(productId);

        if (product == null)
            throw new NotFoundException(
                "Không tìm thấy Product.");

        // 2. Check SKU
        var skuExists = await _productVariantRepository
            .ExistsSkuAsync(dto.SKU);

        if (skuExists)
            throw new BadRequestException(
                "SKU đã tồn tại.");

        // 3. Check OptionValue
        var optionValues = new List<OptionValue>();
        foreach(var id in dto.OptionValueIDs)
        {
            var optionValue = await _optionValueRepository.GetByIDAsync(id);
            if(optionValue != null) optionValues.Add(optionValue);
        }
        
        if (optionValues.Count != dto.OptionValueIDs.Count)
            throw new NotFoundException(
                "Một hoặc nhiều OptionValue không tồn tại.");

        // 4. Check OptionValue thuộc Product
        foreach (var optionValue in optionValues)
        {
            
            if (optionValue.ProductOptions.ProductID != productId)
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
        var variant = new ProductVariants
        {
            ProductID = productId,
            SKU = dto.SKU,
            Price = dto.Price
        };

        // 7. Tạo ProductVariantValue
        foreach (var optionValue in optionValues)
        {
            variant.ProductVariantValues.Add(
                new ProductVariantValue
                {
                    OptionValueID = optionValue.OptionValueID
                });
        }

        // 8. Add
        await _productVariantRepository.AddAsync(variant);

        // 9. Save
        await _unitOfWork.SaveChangesAsync();

        // 10. Response
        return MapToResponseDto(variant, optionValues);
    }

        public async Task<List<ProductVariantResponseDto>>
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
            new ProductVariantResponseDto
            {
                ProductVariantID = variant.ProductVariantID,
                ProductID = variant.ProductID,
                SKU = variant.SKU,
                Price = variant.Price,

                OptionValues = variant.ProductVariantValues
                    .Select(x => new OptionValueResponseDto
                    {
                        OptionValueID = x.OptionValue.OptionValueID,
                        ProductOptionID = x.OptionValue.ProductOptionID,
                        Value = x.OptionValue.Value
                    })
                    .ToList()
            })
            .ToList();
    }

        public async Task<ProductVariantResponseDto>
        GetByIdAsync(int id)
    {
        var variant = await _productVariantRepository
            .GetByIdWithValuesAsync(id);

        if (variant == null)
            throw new NotFoundException(
                "Không tìm thấy ProductVariant.");

        return MapToResponseDto(
            variant,
            variant.ProductVariantValues
                .Select(x => x.OptionValue)
                .ToList());
    }
      public async Task<ProductVariantResponseDto> UpdateAsync(
        int id,
        UpdateProductVariantDto dto)
    {
        // 1. Get variant
        var variant = await _productVariantRepository
            .GetByIdWithValuesAsync(id);

        if (variant == null)
            throw new NotFoundException(
                "Không tìm thấy ProductVariant.");

        // 2. Check SKU
        var skuExists = await _productVariantRepository
            .ExistsSkuAsync(dto.SKU, id);

        if (skuExists)
            throw new BadRequestException(
                "SKU đã tồn tại.");

        // 3. Get OptionValue
        var optionValues = await _optionValueRepository
            .GetByIdsAsync(dto.OptionValueIDs);

        if (optionValues.Count != dto.OptionValueIDs.Count)
            throw new NotFoundException(
                "Một hoặc nhiều OptionValue không tồn tại.");

        // 4. Check OptionValue thuộc Product
        foreach (var optionValue in optionValues)
        {
            if (optionValue.ProductOption.ProductID
                != variant.ProductID)
            {
                throw new BadRequestException(
                    "OptionValue không thuộc Product này.");
            }
        }

        // 5. Check duplicate Option
        var duplicatedOptions = optionValues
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

        // 7. Xóa ProductVariantValue cũ
        variant.ProductVariantValues.Clear();

        // 8. Thêm ProductVariantValue mới
        foreach (var optionValue in optionValues)
        {
            variant.ProductVariantValues.Add(
                new ProductVariantValue
                {
                    ProductVariantID = variant.ProductVariantID,
                    OptionValueID = optionValue.OptionValueID
                });
        }

        // 9. Update
        await _productVariantRepository.UpdateAsync(variant);

        // 10. Save
        await _unitOfWork.SaveChangesAsync();

        return MapToResponseDto(
            variant,
            optionValues);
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