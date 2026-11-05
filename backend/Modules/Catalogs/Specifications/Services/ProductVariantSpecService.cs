public class ProductVariantSpecificationService
    : IProductVariantSpecificationService
{
    private readonly IProductVariantSpecificationRepository _repository;
    private readonly IAttributeRepository _attributeRepository;
    private readonly IProductVariantRepository _productVariantRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IProductRepository _productRepository;
    private readonly IOptionTemplateService _templates;

    // Trước s12: không SaveChanges → thông số variant không bao giờ được lưu
    public ProductVariantSpecificationService(
        IProductVariantSpecificationRepository repository,
        IAttributeRepository attributeRepository,
        IProductVariantRepository productVariantRepository,
        IUnitOfWork unitOfWork,
        IProductRepository productRepository,
        IOptionTemplateService templates)
    {
        _productRepository = productRepository;
        _templates = templates;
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
                "Không tìm thấy thông số (attribute).");

        if (await _productVariantRepository.GetByIdAsync(productVariantId) == null)
            throw new NotFoundException("Không tìm thấy variant.");

        var exists = await _repository.ExistsAsync(
            productVariantId,
            dto.SpecificationId);

        if (exists)
            throw new ConflictException(
                "Biến thể đã có thông số này, hãy sửa giá trị thay vì tạo mới.");

        // Chỉ lưu giá trị đúng kiểu của attribute (luật chung AttributeValueRules, s15e)
        var value = AttributeValueRules.Normalize(
            specification.DataType, dto.ValueString, dto.ValueDecimal, dto.ValueBool, dto.ValueInt);

        var entity = new ProductVariantSpecification
        {
            ProductVariantId = productVariantId,
            AttributeId = dto.SpecificationId,
            CreatedAt = DateTime.UtcNow
        };
        Apply(entity, value);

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
        var entity = await GetOrThrowAsync(id);

        return Map(entity, entity.Attribute);
    }

    // s15e: trước chỉ xóa rồi tạo lại được
    public async Task<ProductVariantSpecificationResponseDto> UpdateAsync(int id, UpdateAttributeValueDto dto)
    {
        var entity = await GetOrThrowAsync(id);

        Apply(entity, AttributeValueRules.Normalize(
            entity.Attribute.DataType, dto.ValueString, dto.ValueDecimal, dto.ValueBool, dto.ValueInt));
        entity.UpdatedAt = DateTime.UtcNow;

        await _unitOfWork.SaveChangesAsync();

        return Map(entity, entity.Attribute);
    }

    public async Task DeleteAsync(int id)
    {
        var entity = await GetOrThrowAsync(id);

        // Thông số bắt buộc cấp phiên bản của danh mục không gỡ được (user 2026-11-05, cùng luật cấp sản phẩm); sửa giá trị thì được
        var variant = await _productVariantRepository.GetByIdAsync(entity.ProductVariantId)
            ?? throw new NotFoundException("Không tìm thấy variant.");
        var product = await _productRepository.GetByIdAsync(variant.ProductID)
            ?? throw new NotFoundException("Không tìm thấy sản phẩm.");
        var remaining = (await _repository.GetByProductVariantIdAsync(entity.ProductVariantId))
            .Where(x => x.Id != entity.Id)
            .Select(x => x.AttributeId);
        if ((await _templates.MissingRequiredAttributesAsync(product.CategoryID, remaining, AttributeLevel.Variant)).Count > 0)
            throw new BadRequestException($"Không xóa được: \"{entity.Attribute.Name}\" là thông số bắt buộc của phiên bản. Hãy sửa giá trị thay vì xóa.");

        _repository.Delete(entity);
        await _unitOfWork.SaveChangesAsync();
    }

    private async Task<ProductVariantSpecification> GetOrThrowAsync(int id)
    {
        return await _repository.GetByIdWithSpecificationAsync(id)
            ?? throw new NotFoundException("Không tìm thấy thông số của biến thể.");
    }

    private static void Apply(ProductVariantSpecification entity, AttributeValueRules.AttributeValue value)
    {
        entity.ValueString = value.ValueString;
        entity.ValueDecimal = value.ValueDecimal;
        entity.ValueBool = value.ValueBool;
        entity.ValueInt = value.ValueInt;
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

            ValueInt = entity.ValueInt,

            DisplayValue = AttributeValueRules.Display(
                specification.DataType, specification.Unit, entity.ValueString, entity.ValueDecimal, entity.ValueBool, entity.ValueInt)
        };
    }
}