public class ProductAttributeService
    : IProductAttributeService
{
    private readonly IProductAttributeRepository _repository;
    private readonly IAttributeRepository _attributeRepository;

    public ProductAttributeService(
        IProductAttributeRepository repository,
        IAttributeRepository attributeRepository)
    {
        _repository = repository;
        _attributeRepository = attributeRepository;
    }

    public async Task<ProductAttributeResponseDto>
        CreateAsync(
            int productId,
            CreateProductAttributeDto dto)
    {
        var attribute =
            await _attributeRepository.GetByIdAsync(
                dto.AttributeId);

        if (attribute == null)
            throw new KeyNotFoundException(
                "Attribute not found.");

        if (await _repository.ExistsAsync(
                productId,
                dto.AttributeId))
        {
            throw new InvalidOperationException(
                "This attribute already exists for this product.");
        }

        ValidateValue(attribute.DataType, dto);

        var entity = new ProductAttribute
        {
            ProductId = productId,
            AttributeId = dto.AttributeId,

            ValueString = dto.ValueString,
            ValueDecimal = dto.ValueDecimal,
            ValueBool = dto.ValueBool,
            ValueInt = dto.ValueInt
        };

        await _repository.AddAsync(entity);

        return Map(entity, attribute);
    }

    public async Task<List<ProductAttributeResponseDto>>
        GetByProductIdAsync(int productId)
    {
        var entities =
            await _repository.GetByProductIdAsync(productId);

        return entities
            .Select(x => Map(x, x.Attribute))
            .ToList();
    }

    public async Task<ProductAttributeResponseDto>
        GetByIdAsync(int productId, int id)
    {
        var entity =
            await _repository.GetByIdWithAttributeAsync(
                productId,
                id);

        if (entity == null)
            throw new KeyNotFoundException(
                "Product attribute not found.");

        return Map(entity, entity.Attribute);
    }

    public async Task DeleteAsync(
        int productId,
        int id)
    {
        var entity =
            await _repository.GetByIdWithAttributeAsync(
                productId,
                id);

        if (entity == null)
            throw new KeyNotFoundException(
                "Product attribute not found.");

        await _repository.DeleteByIdAsync(entity.Id);
    }

    private static void ValidateValue(
        AttributeDataType dataType,
        CreateProductAttributeDto dto)
    {
        switch (dataType)
        {
            case AttributeDataType.String:

                if (dto.ValueString == null)
                    throw new ArgumentException(
                        "ValueString is required.");

                break;

            case AttributeDataType.Decimal:

                if (dto.ValueDecimal == null)
                    throw new ArgumentException(
                        "ValueDecimal is required.");

                break;

            case AttributeDataType.Integer:

                if (dto.ValueInt == null)
                    throw new ArgumentException(
                        "ValueInt is required.");

                break;

            case AttributeDataType.Boolean:

                if (dto.ValueBool == null)
                    throw new ArgumentException(
                        "ValueBool is required.");

                break;

            default:
                throw new ArgumentException(
                    "Unsupported attribute data type.");
        }
    }

    private static ProductAttributeResponseDto Map(
        ProductAttribute entity,
        Attribute attribute)
    {
        return new ProductAttributeResponseDto
        {
            ProductAttributeId = entity.Id,

            ProductId = entity.ProductId,

            AttributeId = entity.AttributeId,

            AttributeName = attribute.Name,

            Unit = attribute.Unit,

            DataType = attribute.DataType,

            ValueString = entity.ValueString,

            ValueDecimal = entity.ValueDecimal,

            ValueBool = entity.ValueBool,

            ValueInt = entity.ValueInt
        };
    }
}