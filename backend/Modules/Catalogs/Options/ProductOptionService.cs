using Microsoft.EntityFrameworkCore;
public class ProductOptionService : IProductOptionService
{
    private readonly IProductOptionRepository _productOptionRepository;
    private readonly IProductRepository _productRepository;
    private readonly IProductVariantRepository _productVariantRepository;
    private readonly IBaseRepository<ProductVariantValue> _productVariantValueRepository;
    private readonly IBaseRepository<OptionValue> _optionValueRepository;
    private readonly IBaseRepository<OptionTemplate> _templates;

    private readonly IUnitOfWork _unitOfWork;


    public ProductOptionService(
        IProductOptionRepository productOptionRepository,
        IProductRepository productRepository,
        IProductVariantRepository productVariantRepository,
        IBaseRepository<ProductVariantValue> productVariantValueRepository,
        IBaseRepository<OptionValue> optionValueRepository,
        IBaseRepository<OptionTemplate> templates,
        IUnitOfWork unitOfWork)
    {
        _templates = templates;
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

        // O2: từ mẫu → sao chép tên + giá trị đã chọn, giữ liên kết truy vết
        OptionTemplate? template = null;
        if (dto.TemplateId is { } templateId)
        {
            template = await _templates.GetAllAsync(q => q.Include(x => x.Values).Where(x => x.Id == templateId)) is { Count: 1 } found
                ? found[0]
                : throw new BadRequestException("Không tìm thấy mẫu option.");
        }

        var name = string.IsNullOrWhiteSpace(dto.Name) ? template?.Name : dto.Name.Trim();
        if (string.IsNullOrWhiteSpace(name))
            throw new BadRequestException("Tên option không được để trống.");
        if (await _productOptionRepository.ExistsAsync(product.Id, name))
            throw new BadRequestException("Option này đã có rồi.");

        var picked = new List<(string Value, int? TemplateValueId)>();
        if (template != null)
        {
            var wanted = (dto.TemplateValueIds ?? []).Distinct().ToList();
            if (wanted.Any(id => template.Values.All(v => v.Id != id)))
                throw new BadRequestException("Có giá trị không thuộc mẫu option.");
            picked.AddRange(template.Values
                .Where(v => wanted.Count == 0 || wanted.Contains(v.Id))
                .OrderBy(v => v.SortOrder).ThenBy(v => v.Id)
                .Select(v => (v.Value, (int?)v.Id)));
        }
        foreach (var value in (dto.Values ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()))
            if (picked.All(p => p.Value != value))
                picked.Add((value, null));

        var existingValue = string.IsNullOrWhiteSpace(dto.ValueForExistingVariants) ? null : dto.ValueForExistingVariants.Trim();
        if (existingValue != null && picked.All(p => p.Value != existingValue))
            picked.Insert(0, (existingValue, null));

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
            OptionTemplateId = template?.Id,
            SortOrder = options.Count == 0 ? 0 : options.Max(x => x.SortOrder) + 1
        };
        for (var i = 0; i < picked.Count; i++)
            newOpt.OptionValues.Add(new OptionValue { Value = picked[i].Value, OptionTemplateValueId = picked[i].TemplateValueId, SortOrder = i });

        // Dùng transaction của caller nếu có (tạo sản phẩm kèm option, O2)
        var ownsTransaction = !_unitOfWork.HasActiveTransaction;
        if (ownsTransaction)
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

            if (ownsTransaction)
                await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            if (ownsTransaction)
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
            TemplateId = option.OptionTemplateId,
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
