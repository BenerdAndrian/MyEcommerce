public class OptionValueService : IOptionValueService
{
    private readonly IOptionValueRepository _optionValueRepository;
    private readonly IProductOptionRepository _productOptionRepository;
    private readonly IUnitOfWork _unitOfWork;

    public OptionValueService(IProductOptionRepository productOptionRepository,IOptionValueRepository OptionValueRepository,IUnitOfWork unitOfWork)
    {
        _productOptionRepository = productOptionRepository;
        _optionValueRepository = OptionValueRepository;
       _unitOfWork = unitOfWork;
    }

    public async Task<OptionValueResponseDto> CreateAsync(
    int productOptionId,
    CreateOptionValueDto dto)
{
    var productOption = await _productOptionRepository
        .GetByIdAsync(productOptionId);

    if (productOption == null)
        throw new NotFoundException(
            "Không tìm thấy ProductOption.");

    var existed = await _optionValueRepository
        .ExistsAsync(productOptionId, dto.Value);

    if (existed)
        throw new BadRequestException(
            "OptionValue đã tồn tại.");

    var siblings = await _optionValueRepository.GetByProductOptionIdAsync(productOptionId);
    var optionValue = new OptionValue
    {
        ProductOptionID = productOptionId,
        Value = dto.Value,
        // Thêm vào cuối danh sách hiển thị (s15e O1)
        SortOrder = siblings.Count == 0 ? 0 : siblings.Max(x => x.SortOrder) + 1
    };

    await _optionValueRepository.AddAsync(optionValue);

    await _unitOfWork.SaveChangesAsync();

    return new OptionValueResponseDto
    {
        OptionValueID = optionValue.Id,
        ProductOptionID = optionValue.ProductOptionID,
        Value = optionValue.Value,
        SortOrder = optionValue.SortOrder
    };
}

public async Task<OptionValueResponseDto> GetByIdAsync(int id)
{
    var optionValue = await _optionValueRepository
        .GetByIdAsync(id);

    if (optionValue == null)
        throw new NotFoundException(
            "Không tìm thấy OptionValue.");

    return new OptionValueResponseDto
    {
        OptionValueID = optionValue.Id,
        ProductOptionID = optionValue.ProductOptionID,
        Value = optionValue.Value,
        SortOrder = optionValue.SortOrder
    };
}

public async Task<List<OptionValueResponseDto>>
    GetByProductOptionIdAsync(int productOptionId)
{
    var productOption = await _productOptionRepository
        .GetByIdAsync(productOptionId);

    if (productOption == null)
        throw new NotFoundException(
            "Không tìm thấy ProductOption.");

    var values = await _optionValueRepository
        .GetByProductOptionIdAsync(productOptionId);

    return values.Select(x => new OptionValueResponseDto
    {
        OptionValueID = x.Id,
        ProductOptionID = x.ProductOptionID,
        Value = x.Value,
        SortOrder = x.SortOrder
    }).ToList();
}

public async Task<OptionValueResponseDto> UpdateAsync(
    int id,
    UpdateOptionValueDto dto)
{
    var optionValue = await _optionValueRepository
        .GetByIdAsync(id);

    if (optionValue == null)
        throw new NotFoundException(
            "Không tìm thấy OptionValue.");

    var existed = await _optionValueRepository
        .ExistsAsync(
            optionValue.ProductOptionID,
            dto.Value);

    if (existed && optionValue.Value != dto.Value)
        throw new BadRequestException(
            "OptionValue đã tồn tại.");

    optionValue.Value = dto.Value;
    if (dto.SortOrder.HasValue)
        optionValue.SortOrder = dto.SortOrder.Value;

    await _optionValueRepository.UpdateAsync(optionValue);

    await _unitOfWork.SaveChangesAsync();

    return new OptionValueResponseDto
    {
        OptionValueID = optionValue.Id,
        ProductOptionID = optionValue.ProductOptionID,
        Value = optionValue.Value,
        SortOrder = optionValue.SortOrder
    };
}

public async Task DeleteAsync(int id)
{
    var optionValue = await _optionValueRepository
        .GetByIdAsync(id);

    if (optionValue == null)
        throw new NotFoundException(
            "Không tìm thấy OptionValue.");

    // Đang được ProductVariant dùng: khóa ngoại chặn → 409
    await _optionValueRepository.DeleteByIdAsync(optionValue.Id);

    await DbConstraintErrors.SaveDeletionAsync(_unitOfWork, "Giá trị tùy chọn đang được biến thể sản phẩm sử dụng, không thể xóa.");
}
}