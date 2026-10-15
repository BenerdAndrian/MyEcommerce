using System.Text.Json;
using AutoMapper;
using ef;
using Infrastructure.Storage.Contracts;

public class PackagingSpecService : IPackagingSpecService
{
    private readonly IPackagingSpecRepository _packagingSpecRepository;
    private readonly IProductRepository _productRepository;
    private readonly IProductVariantRepository _productVariantRepository;
    private readonly IImageDeletionJobService _imageDeletionJobService;
    private readonly IImageService _imageService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public PackagingSpecService(
     IPackagingSpecRepository packagingSpecRepository,
     IProductRepository productRepository,
     IProductVariantRepository productVariantRepository,
     IImageDeletionJobService imageDeletionJobService,
     IImageService imageService,
     IUnitOfWork unitOfWork,
     IMapper mapper)
    {
        _imageService = imageService;
        _packagingSpecRepository = packagingSpecRepository;
        _productRepository = productRepository;
        _productVariantRepository = productVariantRepository;
        _imageDeletionJobService = imageDeletionJobService;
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
    
   public async Task<PackagingSpec> GetPackagingSpecByIdAndQuantityAsync(
    int productVariantId,
    int quantity)
{
    if (quantity <= 0)
        throw new ArgumentOutOfRangeException(nameof(quantity));

    var exactSpec = await _packagingSpecRepository
        .GetByProductVariantIdAndQuantity(productVariantId, quantity);

    if (exactSpec != null)
        return exactSpec;

    decimal totalWeight = 0;
    decimal totalHeight = 0;
    decimal maxWidth = 0;
    decimal maxLength = 0;

    var remainingQuantity = quantity;

    while (remainingQuantity > 0)
    {
        var spec = await _packagingSpecRepository
            .GetByProductVariantIdAndMaxApplicableQuantity(
                productVariantId,
                remainingQuantity);

        if (spec == null || spec.Quantity <= 0 ||
            spec.Quantity > remainingQuantity)
        {
            throw new InvalidOperationException(
                $"Không tìm thấy PackagingSpec phù hợp cho ProductVariantId={productVariantId}, Quantity={remainingQuantity}.");
        }

        totalWeight += spec.Weight;
        totalHeight += spec.Height;
        maxWidth = Math.Max(maxWidth, spec.Width);
        maxLength = Math.Max(maxLength, spec.Length);

        remainingQuantity -= spec.Quantity;
    }

    return new PackagingSpec
    {
        ProductVariantId = productVariantId,
        Quantity = quantity,
        Weight = totalWeight,
        Height = totalHeight,
        Width = maxWidth,
        Length = maxLength
    };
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
        int id,
        UpdatePackagingSpecDto dto)
    {
        var product =
            await _productRepository.GetByIdAsync(id);

        if (product == null)
            throw new NotFoundException(
                "Không tìm thấy sản phẩm.");

        var spec =
            await _packagingSpecRepository.GetByProductIdAsync(id);

        if (spec == null)
            throw new NotFoundException(
                "Không tìm thấy PackagingSpec.");

        await UpdatePackagingSpecAsync(spec, dto);
    }

    public async Task CreateProductPackagingSpec(int productid, CreatePackagingSpecDto dto)
    {
        var product =
         await _productRepository.GetByIdAsync(productid);

        if (product == null)
            throw new NotFoundException(
                "Không tìm thấy sản phẩm.");

        var productPackagingSpec = new PackagingSpec
        {
            ProductId = productid,
        };
        await CreatePackagingSpecDtoAsync(productPackagingSpec, dto);
    }

    public async Task CreateProductVariantPackagingSpec(int productVariantid, CreatePackagingSpecDto dto)
    {
        var productVariant =
         await _productVariantRepository.GetByIdAsync(productVariantid);

        if (productVariant == null)
            throw new NotFoundException(
                "Không tìm thấy sản phẩm.");

        var productPackagingSpec = new PackagingSpec
        {
            ProductVariantId = productVariantid,
        };
        await CreatePackagingSpecDtoAsync(productPackagingSpec, dto);
    }

    // Tạo spec đơn vị (Quantity = 1) cho product hoặc variant.
    // Trước đây: không SaveChanges (API báo thành công nhưng không lưu) và IsActive = false (checkout
    // chỉ đọc spec active) → sửa ở session 7.
    private async Task CreatePackagingSpecDtoAsync(PackagingSpec spec, CreatePackagingSpecDto dto)
    {
        if (dto.Weight <= 0 || dto.Width <= 0 || dto.Length <= 0 || dto.Height <= 0)
        {
            throw new BadRequestException(
                "Cân nặng (gram) và kích thước (cm) đóng gói phải lớn hơn 0.");
        }

        // Unique (chủ, Quantity): báo 409 thay vì lỗi unique index của DB
        var duplicated = await _packagingSpecRepository.GetAllAsync(q => q.Where(x =>
            x.Quantity == 1 &&
            (spec.ProductVariantId != null
                ? x.ProductVariantId == spec.ProductVariantId
                : x.ProductId == spec.ProductId && x.ProductVariantId == null)));

        if (duplicated.Count > 0)
        {
            throw new ConflictException(
                "Sản phẩm này đã có thông số đóng gói, hãy dùng chức năng cập nhật.");
        }

        spec.IsActive = true;

        spec.Width = dto.Width;
        spec.Weight = dto.Weight;
        spec.Height = dto.Height;
        spec.Length = dto.Length;
        spec.Quantity = 1;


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
        await _packagingSpecRepository.AddAsync(spec);
        await _unitOfWork.SaveChangesAsync();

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
        // Cùng điều kiện với lúc tạo (trước s14 sửa được thành 0 → tính kiện/phí ship sai)
        if (dto.Weight <= 0 || dto.Width <= 0 || dto.Length <= 0 || dto.Height <= 0)
        {
            throw new BadRequestException(
                "Cân nặng (gram) và kích thước (cm) đóng gói phải lớn hơn 0.");
        }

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
            await _imageDeletionJobService.EnqueueDeletionAsync(
                oldPublicId);
        }

        await _unitOfWork.SaveChangesAsync();
    }

    public async Task<List<PackagingChange>> CheckoutReconcile(
          List<PackagingReconcileInput> inputs)
    {
        if (inputs.Count == 0)
        {
            return [];
        }

        var packagingSpecIds = inputs
            .Select(x => x.PackagingSpecId)
            .Distinct()
            .ToList();

        var packagingSpecs =
            await _packagingSpecRepository
                .GetByIdsAsync(packagingSpecIds);

        var packagingDictionary =
            packagingSpecs.ToDictionary(
                x => x.Id);

        var changes = new List<PackagingChange>();

        foreach (var input in inputs)
        {
            // =====================================================
            // NOT FOUND
            // =====================================================

            if (!packagingDictionary.TryGetValue(
                    input.PackagingSpecId,
                    out var packaging))
            {
                changes.Add(new PackagingChange
                {
                    Type =
                        PackagingChangeType.NotFound,

                    ProductVariantId =
                        input.ProductVariantId,

                    PackagingSpecId =
                        input.PackagingSpecId,

                    OldValue =
                        CreateSnapshot(input),

                    NewValue = null,

                    Message =
                        $"PackagingSpec {input.PackagingSpecId} " +
                        $"was not found."
                });

                continue;
            }

            // =====================================================
            // UNAVAILABLE
            // =====================================================

            if (!packaging.IsActive)
            {
                changes.Add(new PackagingChange
                {
                    Type =
                        PackagingChangeType.Unavailable,

                    ProductVariantId =
                        input.ProductVariantId,

                    PackagingSpecId =
                        input.PackagingSpecId,

                    OldValue =
                        CreateSnapshot(input),

                    NewValue =
                        CreateSnapshot(packaging),

                    Message =
                        $"PackagingSpec {input.PackagingSpecId} " +
                        $"is no longer available."
                });

                continue;
            }

            // =====================================================
            // DATA CHANGED
            // =====================================================

            var oldSnapshot =
                CreateSnapshot(input);

            var newSnapshot =
                CreateSnapshot(packaging);

            if (!IsSame(
                    oldSnapshot,
                    newSnapshot))
            {
                changes.Add(new PackagingChange
                {
                    Type =
                        PackagingChangeType.DataChanged,

                    ProductVariantId =
                        input.ProductVariantId,

                    PackagingSpecId =
                        input.PackagingSpecId,

                    OldValue =
                        oldSnapshot,

                    NewValue =
                        newSnapshot,

                    Message =
                        $"PackagingSpec {input.PackagingSpecId} " +
                        $"has changed."
                });
            }
        }

        return changes;
    }

    private static PackagingSnapshot CreateSnapshot(
        PackagingReconcileInput input)
    {
        return new PackagingSnapshot
        {
            PackagingSpecId =
                input.PackagingSpecId,

            Length =
                input.Length,

            Width =
                input.Width,

            Height =
                input.Height,

            Weight =
                input.Weight
        };
    }

    private static PackagingSnapshot CreateSnapshot(
        PackagingSpec packaging)
    {
        return new PackagingSnapshot
        {
            PackagingSpecId =
                packaging.Id,

            Length =
                packaging.Length,

            Width =
                packaging.Width,

            Height =
                packaging.Height,

            Weight =
                packaging.Weight
        };
    }

    private static bool IsSame(
        PackagingSnapshot oldValue,
        PackagingSnapshot newValue)
    {
        return
            oldValue.PackagingSpecId ==
                newValue.PackagingSpecId &&

            oldValue.Length ==
                newValue.Length &&

            oldValue.Width ==
                newValue.Width &&

            oldValue.Height ==
                newValue.Height &&

            oldValue.Weight ==
                newValue.Weight;
    }
}
