public class AttributeService : IAttributeService
{
    private readonly IAttributeRepository _attributeRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IBaseRepository<ProductAttribute> _productAttributeRepository;
    private readonly IBaseRepository<ProductVariantSpecification> _variantSpecificationRepository;

    // Trước s12: không SaveChanges ở đâu cả → tạo/sửa/xóa thuộc tính trả 200 nhưng không lưu gì
    public AttributeService(
        IAttributeRepository attributeRepository,
        IUnitOfWork unitOfWork,
        IBaseRepository<ProductAttribute> productAttributeRepository,
        IBaseRepository<ProductVariantSpecification> variantSpecificationRepository)
    {
        _productAttributeRepository = productAttributeRepository;
        _variantSpecificationRepository = variantSpecificationRepository;
        _attributeRepository = attributeRepository;
        _unitOfWork = unitOfWork;
    }

    // =========================================================
    // CREATE
    // =========================================================
   public async Task<AttributeResponseDto> CreateAttributeAsync(
    CreateAttributeDto dto)
{
    var name = dto.Name.Trim();

    if (await _attributeRepository.ExistsByNameAsync(name))
        throw new ConflictException("Thông số (attribute) đã tồn tại.");

    var attribute = new Attribute
    {
        Name = name,
        Unit = string.IsNullOrWhiteSpace(dto.Unit)
            ? null
            : dto.Unit.Trim(),
        DataType = dto.DataType
    };

    await _attributeRepository.AddAsync(attribute);
    await _unitOfWork.SaveChangesAsync();

    return new AttributeResponseDto
    {
        AttributeId = attribute.Id,
        Name = attribute.Name,
        Unit = attribute.Unit,
        DataType = attribute.DataType
    };
}

    // =========================================================
    // GET ALL
    // =========================================================
    public async Task<List<AttributeResponseDto>>
        GetAllAttributesAsync()
    {
        var attributes =
            await _attributeRepository.GetAllAsync();

        // s15e: trả đủ đơn vị + kiểu (trước chỉ Id/Name → admin không biết nhập ô giá trị nào)
        return attributes
            .OrderBy(x => x.Name)
            .Select(x => new AttributeResponseDto
            {
                AttributeId = x.Id,
                Name = x.Name,
                Unit = x.Unit,
                DataType = x.DataType
            })
            .ToList();
    }

    // =========================================================
    // GET BY ID
    // =========================================================
    public async Task<AttributeResponseDto>
        GetAttributeByIdAsync(int id)
    {
        var attribute =
            await _attributeRepository.GetByIdAsync(id);

        if (attribute == null)
        {
            throw new NotFoundException(
                "Không tìm thấy thông số (attribute).");
        }

        return new AttributeResponseDto
        {
            AttributeId = attribute.Id,
            Name = attribute.Name,
            Unit = attribute.Unit,
            DataType = attribute.DataType
        };
    }

    // =========================================================
    // UPDATE
    // =========================================================
    public async Task<AttributeResponseDto>
        UpdateAttributeAsync(
            int id,
            UpdateAttributeDto dto)
    {
        var attribute =
            await _attributeRepository.GetByIdAsync(id);

        if (attribute == null)
        {
            throw new NotFoundException(
                "Không tìm thấy thông số (attribute).");
        }

        var name = dto.Name.Trim();

        var exists =
            await _attributeRepository.ExistsByNameAsync(
                name,
                id);

        if (exists)
        {
            throw new ConflictException(
                $"Thông số '{name}' đã tồn tại.");
        }

        // Trước s14 Unit/DataType bị bỏ qua khi sửa. Giá trị lưu theo cột của DataType → chỉ đổi kiểu khi
        // chưa sản phẩm nào dùng thuộc tính
        // s15e: tính cả thông số variant (trước chỉ xét sản phẩm → đổi kiểu làm giá trị variant nằm sai ô)
        if (dto.DataType != attribute.DataType &&
            ((await _productAttributeRepository.GetAllAsync(q => q.Where(x => x.AttributeId == id).Take(1))).Count > 0 ||
             (await _variantSpecificationRepository.GetAllAsync(q => q.Where(x => x.AttributeId == id).Take(1))).Count > 0))
        {
            throw new ConflictException("Thuộc tính đang được sản phẩm sử dụng, không thể đổi kiểu dữ liệu.");
        }

        attribute.Name = name;
        attribute.Unit = string.IsNullOrWhiteSpace(dto.Unit) ? null : dto.Unit.Trim();
        attribute.DataType = dto.DataType;

        await _attributeRepository.UpdateAsync(attribute);
        await _unitOfWork.SaveChangesAsync();

        return new AttributeResponseDto
        {
            AttributeId = attribute.Id,
            Name = attribute.Name,
            Unit = attribute.Unit,
            DataType = attribute.DataType
        };
    }

    // =========================================================
    // DELETE
    // =========================================================
    public async Task DeleteAttributeAsync(int id)
    {
        var attribute =
            await _attributeRepository.GetByIdAsync(id);

        if (attribute == null)
        {
            throw new NotFoundException(
                "Không tìm thấy thông số (attribute).");
        }

        _attributeRepository.Delete(attribute);

        // Đang được sản phẩm/variant dùng (FK Restrict) → 409
        await DbConstraintErrors.SaveDeletionAsync(_unitOfWork, "Thuộc tính đang được sản phẩm sử dụng, không xóa được.");
    }
}