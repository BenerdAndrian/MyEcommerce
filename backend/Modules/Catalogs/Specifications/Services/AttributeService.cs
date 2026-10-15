public class AttributeService : IAttributeService
{
    private readonly IAttributeRepository _attributeRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IBaseRepository<ProductAttribute> _productAttributeRepository;

    // Trước s12: không SaveChanges ở đâu cả → tạo/sửa/xóa thuộc tính trả 200 nhưng không lưu gì
    public AttributeService(
        IAttributeRepository attributeRepository,
        IUnitOfWork unitOfWork,
        IBaseRepository<ProductAttribute> productAttributeRepository)
    {
        _productAttributeRepository = productAttributeRepository;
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
        throw new ConflictException("Attribute already exists.");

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

        return attributes
            .Select(x => new AttributeResponseDto
            {
                AttributeId = x.Id,
                Name = x.Name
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
                $"Attribute with id {id} was not found.");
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
                $"Attribute with id {id} was not found.");
        }

        var name = dto.Name.Trim();

        var exists =
            await _attributeRepository.ExistsByNameAsync(
                name,
                id);

        if (exists)
        {
            throw new ConflictException(
                $"Attribute '{name}' already exists.");
        }

        // Trước s14 Unit/DataType bị bỏ qua khi sửa. Giá trị lưu theo cột của DataType → chỉ đổi kiểu khi
        // chưa sản phẩm nào dùng thuộc tính
        if (dto.DataType != attribute.DataType &&
            (await _productAttributeRepository.GetAllAsync(q => q.Where(x => x.AttributeId == id).Take(1))).Count > 0)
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
                $"Attribute with id {id} was not found.");
        }

        await _attributeRepository.DeleteByIdAsync(attribute.Id);

        try
        {
            await _unitOfWork.SaveChangesAsync();
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            // Đang được sản phẩm/variant dùng (FK Restrict)
            throw new ConflictException("Thuộc tính đang được sản phẩm sử dụng, không xóa được.");
        }
    }
}