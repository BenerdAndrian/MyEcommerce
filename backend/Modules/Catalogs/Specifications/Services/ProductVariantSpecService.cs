public class ProductVariantSpecificationService
    : IProductVariantSpecificationService
{
    private readonly IProductVariantSpecificationRepository _repository;
    private readonly IAttributeRepository _attributeRepository;
    private readonly IProductVariantRepository _productVariantRepository;
    private readonly IUnitOfWork _unitOfWork;

    // Trước s12: không SaveChanges → thông số variant không bao giờ được lưu
    public ProductVariantSpecificationService(
        IProductVariantSpecificationRepository repository,
        IAttributeRepository attributeRepository,
        IProductVariantRepository productVariantRepository,
        IUnitOfWork unitOfWork)
    {
        _productVariantRepository = productVariantRepository;
        _unitOfWork = unitOfWork;
        _repository = repository;
        _attributeRepository = attributeRepository;
    }

    public async Task<ProductVariantSpecificationResponseDto>
        CreateAsync(
            int productVariantId,
            CreateProductVariantSpecificationDto dto)
    {
        var specification =
            await _attributeRepository.GetByIdAsync(
                dto.SpecificationId);

        if (specification == null)
            throw new NotFoundException(
                "Specification not found.");

        if (await _productVariantRepository.GetByIdAsync(productVariantId) == null)
            throw new NotFoundException("Không tìm thấy variant.");

        var exists = await _repository.ExistsAsync(
            productVariantId,
            dto.SpecificationId);

        if (exists)
            throw new ConflictException(
                "This specification already exists for this product variant.");

        ValidateValue(
            specification.DataType,
            dto);

        var entity = new ProductVariantSpecification
        {
            ProductVariantId = productVariantId,

            AttributeId = dto.SpecificationId,

            ValueString = dto.ValueString,
            ValueDecimal = dto.ValueDecimal,
            ValueBool = dto.ValueBool,
            ValueInt = dto.ValueInt
        };

        await _repository.AddAsync(entity);
        await _unitOfWork.SaveChangesAsync();

        return Map(entity, specification);
    }

    public async Task<List<ProductVariantSpecificationResponseDto>>
        GetByProductVariantIdAsync(int productVariantId)
    {
        var entities =
            await _repository.GetByProductVariantIdAsync(
                productVariantId);

        return entities
            .Select(x => Map(x, x.Attribute))
            .ToList();
    }

    public async Task<ProductVariantSpecificationResponseDto>
        GetByIdAsync(int id)
    {
        var entity =
            await _repository.GetByIdWithSpecificationAsync(id);

        if (entity == null)
            throw new NotFoundException(
                "Product variant specification not found.");

        return Map(entity, entity.Attribute);
    }

    public async Task DeleteAsync(int id)
    {
        var entity =
            await _repository.GetByIdWithSpecificationAsync(id);

        if (entity == null)
            throw new NotFoundException(
                "Product variant specification not found.");

        await _repository.DeleteByIdAsync(entity.Id);
        await _unitOfWork.SaveChangesAsync();
    }

    private static void ValidateValue(
        AttributeDataType dataType,
        CreateProductVariantSpecificationDto dto)
    {
        switch (dataType)
        {
            case AttributeDataType.String:

                if (dto.ValueString == null)
                    throw new BadRequestException(
                        "ValueString is required.");

                break;

            case AttributeDataType.Decimal:

                if (dto.ValueDecimal == null)
                    throw new BadRequestException(
                        "ValueDecimal is required.");

                break;

            case AttributeDataType.Integer:

                if (dto.ValueInt == null)
                    throw new BadRequestException(
                        "ValueInt is required.");

                break;

            case AttributeDataType.Boolean:

                if (dto.ValueBool == null)
                    throw new BadRequestException(
                        "ValueBool is required.");

                break;

            default:

                throw new BadRequestException(
                    "Unsupported specification data type.");
        }
    }

    private static ProductVariantSpecificationResponseDto Map(
        ProductVariantSpecification entity,
        Attribute specification)
    {
        return new ProductVariantSpecificationResponseDto
        {
            ProductVariantAttributeId = entity.Id,

            ProductVariantId = entity.ProductVariantId,

            AttributeId = entity.AttributeId,

            AttributeName = specification.Name,

            Unit = specification.Unit,

            DataType = specification.DataType,

            ValueString = entity.ValueString,

            ValueDecimal = entity.ValueDecimal,

            ValueBool = entity.ValueBool,

            ValueInt = entity.ValueInt
        };
    }
}