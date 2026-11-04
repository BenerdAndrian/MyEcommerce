public class ProductAttributeService
    : IProductAttributeService
{
    private readonly IProductAttributeRepository _repository;
    private readonly IAttributeRepository _attributeRepository;
    private readonly IBaseRepository<ef.Product> _productRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IOptionTemplateService _templates;

    // Trước s12: không SaveChanges → thuộc tính sản phẩm không bao giờ được lưu
    public ProductAttributeService(
        IProductAttributeRepository repository,
        IAttributeRepository attributeRepository,
        IBaseRepository<ef.Product> productRepository,
        IUnitOfWork unitOfWork,
        IOptionTemplateService templates)
    {
        _templates = templates;
        _repository = repository;
        _attributeRepository = attributeRepository;
        _productRepository = productRepository;
        _unitOfWork = unitOfWork;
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
            throw new NotFoundException(
                "Không tìm thấy thông số (attribute).");

        if (await _productRepository.GetByIdAsync(productId) == null)
            throw new NotFoundException("Không tìm thấy sản phẩm.");

        if (await _repository.ExistsAsync(
                productId,
                dto.AttributeId))
        {
            throw new ConflictException(
                "Sản phẩm đã có thông số này, hãy sửa giá trị thay vì tạo mới.");
        }

        // s15e: luật chung với thông số variant; chỉ lưu ô đúng kiểu (trước lưu cả ô thừa)
        var value = AttributeValueRules.Normalize(
            attribute.DataType, dto.ValueString, dto.ValueDecimal, dto.ValueBool, dto.ValueInt);

        var entity = new ProductAttribute
        {
            ProductId = productId,
            AttributeId = dto.AttributeId,
            CreatedAt = DateTime.UtcNow
        };
        Apply(entity, value);

        await _repository.AddAsync(entity);
        await _unitOfWork.SaveChangesAsync();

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
        return Map(await GetOrThrowAsync(productId, id), null);
    }

    // s15e: trước chỉ xóa rồi tạo lại được
    public async Task<ProductAttributeResponseDto>
        UpdateAsync(int productId, int id, UpdateAttributeValueDto dto)
    {
        var entity = await GetOrThrowAsync(productId, id);

        Apply(entity, AttributeValueRules.Normalize(
            entity.Attribute.DataType, dto.ValueString, dto.ValueDecimal, dto.ValueBool, dto.ValueInt));
        entity.UpdatedAt = DateTime.UtcNow;

        await _unitOfWork.SaveChangesAsync();

        return Map(entity, null);
    }

    public async Task DeleteAsync(
        int productId,
        int id)
    {
        var entity = await GetOrThrowAsync(productId, id);

        // Thông số bắt buộc của danh mục không được gỡ khỏi sản phẩm (trước đây chỉ kiểm khi tạo / đổi danh mục,
        // xóa được → sản phẩm thiếu thông số mà danh mục bắt buộc). Sửa giá trị thì vẫn được.
        var product = await _productRepository.GetByIdAsync(productId)
            ?? throw new NotFoundException("Không tìm thấy sản phẩm.");
        var remaining = (await _repository.GetByProductIdAsync(productId))
            .Where(x => x.Id != entity.Id)
            .Select(x => x.AttributeId);
        if ((await _templates.MissingRequiredAttributesAsync(product.CategoryID, remaining)).Count > 0)
            throw new BadRequestException($"Không xóa được: \"{entity.Attribute.Name}\" là thông số bắt buộc của danh mục. Hãy sửa giá trị thay vì xóa.");

        _repository.Delete(entity);
        await _unitOfWork.SaveChangesAsync();
    }

    private async Task<ProductAttribute> GetOrThrowAsync(int productId, int id)
    {
        return await _repository.GetByIdWithAttributeAsync(productId, id)
            ?? throw new NotFoundException("Không tìm thấy thông số của sản phẩm.");
    }

    private static void Apply(ProductAttribute entity, AttributeValueRules.AttributeValue value)
    {
        entity.ValueString = value.ValueString;
        entity.ValueDecimal = value.ValueDecimal;
        entity.ValueBool = value.ValueBool;
        entity.ValueInt = value.ValueInt;
    }

    private static ProductAttributeResponseDto Map(
        ProductAttribute entity,
        Attribute? attribute)
    {
        attribute ??= entity.Attribute;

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

            ValueInt = entity.ValueInt,

            DisplayValue = AttributeValueRules.Display(
                attribute.DataType, attribute.Unit, entity.ValueString, entity.ValueDecimal, entity.ValueBool, entity.ValueInt)
        };
    }
}
