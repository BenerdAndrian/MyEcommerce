using AutoMapper;

public class PackagingSpecService : IPackagingSpecService
{
    private readonly IPackagingSpecRepository _packagingSpecRepository;
    private readonly IProductRepository _productRepository;
    private readonly IProductVariantRepository _productVariantRepository;
    private readonly IImageService _imageService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

   public PackagingSpecService(
    IPackagingSpecRepository packagingSpecRepository,
    IProductRepository productRepository,
    IProductVariantRepository productVariantRepository,
    IImageService imageService,
    IUnitOfWork unitOfWork,
    IMapper mapper)
{
    _packagingSpecRepository = packagingSpecRepository;
    _productRepository = productRepository;
    _productVariantRepository = productVariantRepository;
    _imageService = imageService;
    _unitOfWork = unitOfWork;
    _mapper = mapper;
}

    public async Task<PackagingResponseDto>
        GetProductPackagingSpecAsync(int productId)
    {
        var spec =
            await _packagingSpecRepository.GetByProductIdAsync(productId);

        if (spec == null)
            throw new NotFoundException(
                "Không tìm thấy PackagingSpec của sản phẩm.");

      return _mapper.Map<PackagingResponseDto>(spec);
    }

    public async Task<PackagingResponseDto>
        GetProductVariantPackagingSpecsAsync(int productVariantId)
    {
        var spec =
            await _packagingSpecRepository
                .GetByProductVariantIdAsync(productVariantId);

        if (spec == null)
            throw new NotFoundException(
                "Không tìm thấy PackagingSpec của product variant.");

       return _mapper.Map<PackagingResponseDto>(spec);
    }

    public async Task<List<PackagingResponseDto>>
        GetAllPackagingSpecsAsync()
    {
        var specs = await _packagingSpecRepository.GetAllAsync();

       return _mapper.Map<List<PackagingResponseDto>>(specs);
    }

    public async Task UpdateProductPackagingSpecsAsync(
        int productId,
        UpdatePackagingSpecDto dto)
    {
        var product =
            await _productRepository.GetByIdAsync(productId);

        if (product == null)
            throw new NotFoundException(
                "Không tìm thấy sản phẩm.");

        var spec =
            await _packagingSpecRepository.GetByProductIdAsync(productId);

        if (spec == null)
            throw new NotFoundException(
                "Không tìm thấy PackagingSpec.");

        await UpdatePackagingSpecAsync(spec, dto);
    }

   
   
   

    public async Task UpdateProductVariantPackagingSpecsAsync(
        int productVariantId,
        UpdatePackagingSpecDto dto)
    {
        var variant =
            await _productVariantRepository.GetByIdAsync(productVariantId);

        if (variant == null)
            throw new NotFoundException(
                "Không tìm thấy product variant.");

        var spec =
            await _packagingSpecRepository
                .GetByProductVariantIdAsync(productVariantId);

        if (spec == null)
            throw new NotFoundException(
                "Không tìm thấy PackagingSpec.");

        await UpdatePackagingSpecAsync(spec, dto);
    }

    private async Task UpdatePackagingSpecAsync(
        PackagingSpec spec,
        UpdatePackagingSpecDto dto)
    {
        var oldPublicId = spec.PublicId;

        // 1. Update thông tin packaging
        spec.Weight = dto.Weight;
        spec.Width = dto.Width;
        spec.Length = dto.Length;
        spec.Height = dto.Height;
        spec.Description = dto.Description;

        // 2. Nếu có image mới
        if (dto.Image != null)
        {
            var result = await _imageService.UploadImagesCore(
                new List<IFormFile> { dto.Image },
                "PackagingSpecs");

            var uploadedImage = result.imageUploadDtos.FirstOrDefault();

            if (uploadedImage == null)
                throw new Exception(
                    "Upload hình ảnh PackagingSpec thất bại.");

            spec.ImageUrl = uploadedImage.ImageUrl;
            spec.PublicId = uploadedImage.PublicId;
        }

        // 3. Save PackagingSpec
        await _packagingSpecRepository.UpdateAsync(spec);

        // 4. Nếu thay image thì tạo job xóa image cũ
        if (dto.Image != null &&
            !string.IsNullOrWhiteSpace(oldPublicId))
        {
            await _imageService.CreateImageDeletionJobAsync(
                oldPublicId);
        }

        await _unitOfWork.SaveChangesAsync();
    }

   public async Task<List<PackagingChange>> CheckoutReconcile(
    List<PackagingReconcileInput> inputs)
{
    var changes = new List<PackagingChange>();

    if (inputs.Count == 0)
        return changes;

    var packagingSpecIds = inputs
        .Where(x => x.PackagingSpecId.HasValue)
        .Select(x => x.PackagingSpecId!.Value)
        .Distinct()
        .ToList();

    var specs =
        await _packagingSpecRepository
            .GetAllByIdsAsync(packagingSpecIds);

    var specDict = specs.ToDictionary(x => x.Id);

    foreach (var input in inputs)
    {
        if (!input.PackagingSpecId.HasValue)
            continue;

        if (!specDict.TryGetValue(
                input.PackagingSpecId.Value,
                out var current))
        {
            changes.Add(new PackagingChange
            {
                Type = PackagingChangeType.NotFound,
                ProductVariantId = input.ProductVariantId,
                PackagingSpecId = input.PackagingSpecId,
                Message = "Packaging specification no longer exists."
            });

            continue;
        }

        if (current.Weight != input.Weight)
        {
            changes.Add(new PackagingChange
            {
                Type = PackagingChangeType.WeightChanged,
                ProductVariantId = input.ProductVariantId,
                PackagingSpecId = input.PackagingSpecId,
                OldValue = input.Weight.ToString(),
                NewValue = current.Weight.ToString()
            });
        }

        if (current.Length != input.Length ||
            current.Width != input.Width ||
            current.Height != input.Height)
        {
            changes.Add(new PackagingChange
            {
                Type = PackagingChangeType.DimensionChanged,
                ProductVariantId = input.ProductVariantId,
                PackagingSpecId = input.PackagingSpecId,
                OldValue =
                    $"{input.Length}x{input.Width}x{input.Height}",
                NewValue =
                    $"{current.Length}x{current.Width}x{current.Height}"
            });
        }
    }

    return changes;
}
}