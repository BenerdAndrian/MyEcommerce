public class AttributeService : IAttributeService
{
    private readonly IAttributeRepository _attributeRepository;

    public AttributeService(
        IAttributeRepository attributeRepository)
    {
        _attributeRepository = attributeRepository;
    }

    // =========================================================
    // CREATE
    // =========================================================
   public async Task<AttributeResponseDto> CreateAttributeAsync(
    CreateAttributeDto dto)
{
    var name = dto.Name.Trim();

    if (await _attributeRepository.ExistsByNameAsync(name))
        throw new Exception("Attribute already exists.");

    var attribute = new Attribute
    {
        Name = name,
        Unit = string.IsNullOrWhiteSpace(dto.Unit)
            ? null
            : dto.Unit.Trim(),
        DataType = dto.DataType
    };

    await _attributeRepository.AddAsync(attribute);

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
            throw new KeyNotFoundException(
                $"Attribute with id {id} was not found.");
        }

        return new AttributeResponseDto
        {
            AttributeId = attribute.Id,
            Name = attribute.Name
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
            throw new KeyNotFoundException(
                $"Attribute with id {id} was not found.");
        }

        var name = dto.Name.Trim();

        var exists =
            await _attributeRepository.ExistsByNameAsync(
                name,
                id);

        if (exists)
        {
            throw new Exception(
                $"Attribute '{name}' already exists.");
        }

        attribute.Name = name;

        await _attributeRepository.UpdateAsync(attribute);

        return new AttributeResponseDto
        {
            AttributeId = attribute.Id,
            Name = attribute.Name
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
            throw new KeyNotFoundException(
                $"Attribute with id {id} was not found.");
        }

        await _attributeRepository.DeleteByIdAsync(attribute.Id);
    }
}