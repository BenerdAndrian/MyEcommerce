using AutoMapper;
using es;

public class TagService : ITagService
{
    private readonly ITagRepository _tagRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IProductTagRepository _productTagRepository;
    private readonly IProductRepository _productRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IMapper _mapper;

    public TagService(
     ITagRepository tagRepository,
     IUnitOfWork unitOfWork,
     IProductTagRepository productTagRepository,
     IProductRepository productRepository,
     ICurrentUserService currentUserService,
     IMapper mapper)
    {
        _currentUserService = currentUserService;
        _tagRepository = tagRepository;
        _unitOfWork = unitOfWork;
        _productTagRepository = productTagRepository;
        _productRepository = productRepository;
        _mapper = mapper;
    }
    // Khách/ẩn danh chỉ thấy tag đang bật và sản phẩm đang bán (s15d; cùng luật ProductService.SellableOnly)
    private bool PublicView => !_currentUserService.IsInRole("Admin");

    public async Task<IEnumerable<TagResponseDto>> GetAllTags()
    {
        var tags = await _tagRepository.GetAllAsync();
        if (tags == null || !tags.Any()) return [];
        return _mapper.Map<List<TagResponseDto>>(PublicView ? tags.Where(x => x.IsActive) : tags);
    }

    public async Task<TagDetailsResponseDto> GetTagById(int id)
    {
        var tag = await _tagRepository.GetTagByIdAsync(id);
        var publicView = PublicView;
        if (tag == null || (publicView && !tag.IsActive)) throw new NotFoundException("không tìm thấy tag này.");

        // Trước: khách thấy cả sản phẩm / variant ngừng bán trong tag
        var productTags = tag.ProductTags
            .Where(x => !publicView || x.Product.IsActive)
            .Select(x => new { x.Product, Prices = x.Product.ProductVariants.Where(v => !publicView || v.IsActive).Select(v => v.Price).ToList() })
            .Select(x => new ProductTagResponseDto
        {
            ProductId = x.Product.Id,
            ProductName = x.Product.ProductName,
            ProductMinPrice = x.Prices.DefaultIfEmpty(0m).Min(),
            ProductMaxPrice = x.Prices.DefaultIfEmpty(0m).Max(),
            ProductDescription = x.Product.Description,
            PrimaryImage = x.Product.ProductImages.FirstOrDefault(x => x.IsPrimary)?.ImageUrl
        }).ToList();

        var tagDetailsResponseDto = _mapper.Map<TagDetailsResponseDto>(tag);
        tagDetailsResponseDto.Products = productTags;
        return tagDetailsResponseDto;

    }

    public async Task<IEnumerable<TagResponseDto>> GetTagsByProductId(int productId)
    {
        var product = await _productRepository.GetByIdAsync(productId);
        if (product == null) throw new NotFoundException("không tìm thấy sản phẩm.");
        var productTags = await _productTagRepository.GetByProductId(productId);

        var publicView = PublicView;
        var tags = (productTags ?? [])
            .Select(x => x.Tag)
            .Where(x => !publicView || x.IsActive)
            .ToList();

        return _mapper.Map<List<TagResponseDto>>(tags);
    }

    public async Task CreateTag(CreateTagDto dto)
    {
        var tag = _mapper.Map<Tag>(dto);
        var sameTag = await _tagRepository.GetSameTag(tag.Slug, tag.Title, tag.TagCode);
        var errors = new List<string>();

        // Chưa có tag trùng thì sameTag = null (trước đây NRE → tạo tag nào cũng 500)
        if (sameTag?.Slug == dto.Slug)
            errors.Add("trùng Slug");

        if (sameTag?.TagCode == dto.TagCode)
            errors.Add("trùng mã code");

        if (sameTag != null && sameTag.Title == dto.Title)
            errors.Add("trùng tên");
        if (errors.Any())
            throw new ConflictException(
                $"Tag thêm mới bị {string.Join(", ", errors)}."
            );
        tag.CreatedAt = DateTime.UtcNow;
        // Tag mới đang bật (cùng luật sản phẩm s15): trước mặc định false → từ s15e (khách chỉ thấy tag bật) tag mới vô hình
        tag.IsActive = true;
        await _tagRepository.AddAsync(tag);
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task UpdateTag(int id, UpdateTagDto dto)
    {
        var tag = await _tagRepository.GetTagByIdAsync(id);
        if (tag == null) throw new NotFoundException("không tìm thấy tag.");

        // Bảng Tags không có unique index: trước s15d sửa sang slug/mã/tên của tag khác tạo bản trùng
        var duplicated = (await _tagRepository.GetAllAsync(q => q.Where(x => x.Id != id &&
            (x.Slug == dto.Slug || x.TagCode == dto.TagCode || (dto.Title != null && x.Title == dto.Title))).Take(1))).Count > 0;
        if (duplicated)
            throw new ConflictException("Slug, mã hoặc tên tag đã được tag khác dùng.");

        tag.Slug = dto.Slug;
        tag.TagCode = dto.TagCode;
        tag.Description = dto.Description;
        tag.Title = dto.Title;
        tag.UpdatedAt = DateTime.UtcNow;
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task DeleteTag(int id)
    {
        var tag = await _tagRepository.GetTagByIdAsync(id);
        if (tag == null) throw new NotFoundException("không tìm thấy tag.");
        await _tagRepository.DeleteByIdAsync(id);
        await DbConstraintErrors.SaveDeletionAsync(_unitOfWork, "Tag đang được sử dụng, không thể xóa.");
    }

    public async Task ActivateTag(int id)
    {
        var tag = await _tagRepository.GetTagByIdAsync(id);
        if (tag == null) throw new NotFoundException("không tìm thấy tag.");
        if (tag.IsActive) throw new BadRequestException("tag đang đc kích hoạt.");
        tag.IsActive = true;
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task DeactivateTag(int id)
    {
        var tag = await _tagRepository.GetTagByIdAsync(id);
        if (tag == null) throw new NotFoundException("không tìm thấy tag.");
        if (!tag.IsActive) throw new BadRequestException("tag đang bị vô hiệu hóa.");
        tag.IsActive = false;
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task AddTagToProduct(int productId, int tagId)
    {
        var product = await _productRepository.GetProductByIdAsync(productId);
        if (product == null) throw new NotFoundException("Không tìm thấy sản phẩm.");
        var tag = await _tagRepository.GetTagByIdAsync(tagId);
        if (tag == null) throw new NotFoundException("Không tìm thấy tag.");
        var productTag = await _productTagRepository.GetProductTagAsync(productId, tagId);
        if (productTag != null) throw new BadRequestException("Tag này hiện đã được gán cho sản phẩm này rồi.");
        product.ProductTags.Add(new ProductTag
        {
            ProductId = productId,
            TagId = tagId
        });
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task RemoveTagFromProduct(int productId, int tagId)
    {
        var product = await _productRepository.GetProductByIdAsync(productId);
        if (product == null) throw new NotFoundException("Không tìm thấy sản phẩm.");
        var tag = await _tagRepository.GetTagByIdAsync(tagId);
        if (tag == null) throw new NotFoundException("Không tìm thấy tag.");
        var productTag = await _productTagRepository.GetProductTagAsync(productId, tagId);
        if (productTag == null) throw new BadRequestException("tag này hiện chưa được gán cho product này.");
        product.ProductTags.Remove(productTag);
        await _unitOfWork.SaveChangesAsync();
    }
}