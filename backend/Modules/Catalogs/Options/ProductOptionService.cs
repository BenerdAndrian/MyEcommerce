public class ProductOptionService : IProductOptionService
{
    private readonly IProductOptionRepository _productOptionRepository;
    private readonly IProductRepository _productRepository;
    private readonly IProductVariantRepository _productVariantRepository;
    private readonly IBaseRepository<ProductVariantValue> _productVariantValueRepository;
    private readonly IBaseRepository<OptionValue> _optionValueRepository;

    private readonly IUnitOfWork _unitOfWork;


    public ProductOptionService(
        IProductOptionRepository productOptionRepository,
        IProductRepository productRepository,
        IProductVariantRepository productVariantRepository,
        IBaseRepository<ProductVariantValue> productVariantValueRepository,
        IBaseRepository<OptionValue> optionValueRepository,
        IUnitOfWork unitOfWork)
    {
        _productOptionRepository = productOptionRepository;
        _productRepository = productRepository;
        _productVariantRepository = productVariantRepository;
        _productVariantValueRepository = productVariantValueRepository;
        _optionValueRepository = optionValueRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<List<ProductOptionResponseDto>> GetProductOptions(int productID)
    {
        // check if productID is real
        var product = await _productRepository.GetByIdAsync(productID);
        if (product == null) throw new NotFoundException("Không tìm thấy product.");

        var productOptions = await _productOptionRepository.GetByProductIdAsync(productID);
        var result = new List<ProductOptionResponseDto>();
        foreach (var option in productOptions)
            result.Add(ToDto(option, await _optionValueRepository.GetAllAsync(q => q.Where(x => x.ProductOptionID == option.Id))));
        return result;
    }

    // s15e O1 (user duyệt 5.3): thêm option = gán 1 giá trị cho mọi variant hiện có, một transaction.
    // Sản phẩm đơn: variant mặc định thành variant "<giá trị>" (giữ Id/SKU/tồn/số đã bán/ảnh/đơn cũ).
    // Sản phẩm đã có option: mọi variant thêm giá trị này → vẫn đủ mọi option, tổ hợp vẫn khác nhau.
    public async Task<ProductOptionResponseDto> CreateProductOption(int productID, CreateProductOptionDto dto)
    {
        var product = await _productRepository.GetByIdAsync(productID);
        if (product == null) throw new NotFoundException("Không tìm thấy product.");

        var name = dto.Name.Trim();
        if (await _productOptionRepository.ExistsAsync(product.Id, name))
            throw new BadRequestException("Option này đã có rồi.");

        var values = (dto.Values ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct()
            .ToList();
        var existingValue = string.IsNullOrWhiteSpace(dto.ValueForExistingVariants) ? null : dto.ValueForExistingVariants.Trim();
        if (existingValue != null && !values.Contains(existingValue))
            values.Insert(0, existingValue);

        var variants = await _productVariantRepository.GetByProductIdWithValuesAsync(productID);
        if (variants.Count > 0 && existingValue == null)
        {
            throw new BadRequestException(
                "Sản phẩm đã có biến thể: cần chọn giá trị của tùy chọn mới cho các biến thể hiện có (valueForExistingVariants).");
        }

        var options = await _productOptionRepository.GetByProductIdAsync(productID);
        var newOpt = new ProductOptions
        {
            ProductID = productID,
            OptionName = name,
            SortOrder = options.Count == 0 ? 0 : options.Max(x => x.SortOrder) + 1
        };
        for (var i = 0; i < values.Count; i++)
            newOpt.OptionValues.Add(new OptionValue { Value = values[i], SortOrder = i });

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            await _productOptionRepository.AddAsync(newOpt);
            await _unitOfWork.SaveChangesAsync();

            if (existingValue != null)
            {
                var valueForExisting = newOpt.OptionValues.Single(x => x.Value == existingValue);
                foreach (var variant in variants)
                    variant.ProductVariantValues.Add(new ProductVariantValue { OptionValueID = valueForExisting.Id });
                await _unitOfWork.SaveChangesAsync();
            }

            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }

        return ToDto(newOpt, newOpt.OptionValues);
    }

    // s15e O1: bỏ option khỏi sản phẩm — giá trị của nó được gỡ khỏi mọi variant nếu các tổ hợp còn lại vẫn khác nhau
    // (VariantOptionRules.CanRemoveOption), không thì 409. ⚠️ Đơn cũ hiển thị option theo dữ liệu sống (chưa snapshot).
    public async Task DeleteProductOption(int productOptionID)
    {
        var option = await _productOptionRepository.GetWithValuesAsync(productOptionID);
        if (option == null) throw new NotFoundException("Không tìm thấy productOption nay.");

        var valueIds = option.OptionValues.Select(x => x.Id).ToHashSet();
        var variants = await _productVariantRepository.GetByProductIdWithValuesAsync(option.ProductID);

        if (!VariantOptionRules.CanRemoveOption(
                variants.Select(v => (IReadOnlyCollection<int>)v.ProductVariantValues.Select(x => x.OptionValueID).ToList()),
                valueIds))
        {
            throw new ConflictException(
                $"Bỏ tùy chọn \"{option.OptionName}\" làm các biến thể trùng tổ hợp: xóa hoặc gộp bớt biến thể trước.");
        }

        foreach (var link in variants.SelectMany(v => v.ProductVariantValues).Where(x => valueIds.Contains(x.OptionValueID)).ToList())
            _productVariantValueRepository.Delete(link);
        foreach (var value in option.OptionValues.ToList())
            _optionValueRepository.Delete(value);
        _productOptionRepository.Delete(option);

        await DbConstraintErrors.SaveDeletionAsync(_unitOfWork, "Tùy chọn đang được dữ liệu khác sử dụng, không thể xóa.");
    }

    public async Task<ProductOptionResponseDto> UpdateProductOption(int productOptionID, UpdateProductOptionDto dto)
    {
       var productOpt = await _productOptionRepository.GetWithValuesAsync(productOptionID);
       if(productOpt == null) throw new NotFoundException("Không tìm thấy productOption này.");
        var name = dto.Name.Trim();
        // Giữ nguyên tên (chỉ gửi lại form) không phải trùng (trước s15d: 400)
        var isOptionExisted = productOpt.OptionName != name &&
            await _productOptionRepository.ExistsAsync(productOpt.ProductID, name);
        if(isOptionExisted) throw new BadRequestException($"sản phẩm đã có option với tên {name} rồi.");
        productOpt.OptionName = name;
        if (dto.SortOrder.HasValue)
            productOpt.SortOrder = dto.SortOrder.Value;
        await _unitOfWork.SaveChangesAsync();
        return ToDto(productOpt, productOpt.OptionValues);
    }

    private static ProductOptionResponseDto ToDto(ProductOptions option, IEnumerable<OptionValue> values)
    {
        return new ProductOptionResponseDto
        {
            ProductOptionID = option.Id,
            ProductID = option.ProductID,
            Name = option.OptionName,
            SortOrder = option.SortOrder,
            Values = values
                .OrderBy(x => x.SortOrder).ThenBy(x => x.Id)
                .Select(x => new OptionValueResponseDto
                {
                    OptionValueID = x.Id,
                    ProductOptionID = option.Id,
                    ProductOptionName = option.OptionName,
                    Value = x.Value,
                    SortOrder = x.SortOrder
                })
                .ToList()
        };
    }
}
