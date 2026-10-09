
using AutoMapper;
using Microsoft.AspNetCore.Http;
using Features.Catalog.Products.Contracts;
using Infrastructure.Storage.Contracts;
using ef;
using es;

namespace Features.Catalog.Products.Services;

public class ProductImageService : IProductImageService
{
    private readonly IProductImageRepository _productImageRepository;
    private readonly IProductRepository _productRepository;
    private readonly ICloudStorageService _cloudStorageService;
    private readonly IImageDeletionJobService _imageDeletionJobService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public ProductImageService(
        IProductImageRepository productImageRepository,
        IProductRepository productRepository,
        ICloudStorageService cloudStorageService,
        IImageDeletionJobService imageDeletionJobService,
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
        _productImageRepository = productImageRepository;
        _productRepository = productRepository;
        _cloudStorageService = cloudStorageService;
        _imageDeletionJobService = imageDeletionJobService;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<UploadProductImagesResponseDto>
        UploadProductImagesAsync(
            int productId,
            List<UploadProductImageDto> images,
            string folder)
    {
        var product = await _productRepository.GetByIdAsync(productId);

        if (product == null)
        {
            throw new NotFoundException(
                "Không tìm thấy sản phẩm có ID này.");
        }

        if (images == null || images.Count == 0)
        {
            return new UploadProductImagesResponseDto
            {
                Uploaded = [],
                Failed = []
            };
        }

        var files = images
            .Select(x => x.Image)
            .ToList();

        // 1. Upload ảnh lên Cloudinary.
        var uploadResults = await UploadImagesCoreAsync(files, folder);

        // 2. Lấy danh sách upload thất bại.
        var failed = uploadResults.FailRes
            .Select(x => new FailedUploadProductImageResDto
            {
                FileName = x.FileName,
                Message = x.Message
            })
            .ToList();

        // 3. Tạo các ProductImage từ ảnh upload thành công.
        var productImages = uploadResults.imageUploadDtos
            .OrderBy(x => x.Index)
            .Select((image, index) => new ProductImage
            {
                ProductID = productId,
                ImageUrl = image.ImageUrl,
                PublicId = image.PublicId,
                IsPrimary = index == 0,
                DisplayOrder = index
            })
            .ToList();

        if (productImages.Count == 0)
        {
            return new UploadProductImagesResponseDto
            {
                Uploaded = [],
                Failed = failed
            };
        }

        // 4. Lưu các record ảnh vào database.
        try
        {
            foreach (var image in productImages)
            {
                await _productImageRepository.AddAsync(image);
            }

            await _unitOfWork.SaveChangesAsync();
        }
        catch
        {
            // DB thất bại: cố gắng xóa các ảnh vừa upload.
            foreach (var image in productImages)
            {
                try
                {
                    await _cloudStorageService.DeleteAsync(image.PublicId);
                }
                catch
                {
                    // Nên log lỗi để xử lý ảnh mồ côi trên Cloudinary.
                }
            }

            throw;
        }

        // 5. Trả kết quả.
        var uploaded = productImages
            .Select(image =>
                _mapper.Map<SuccessUploadProductImageResDto>(image))
            .ToList();

        return new UploadProductImagesResponseDto
        {
            Uploaded = uploaded,
            Failed = failed
        };
    }

    public async Task<List<UploadImageToCloudDto>>
        GetProductImagesAsync(int productId)
    {
        var images =
            await _productImageRepository.GetProductImgByIDAsync(productId);

        return images.Select(image => new UploadImageToCloudDto
        {
            IsPrimary = image.IsPrimary,
            Url = image.ImageUrl,
            PublicId = image.PublicId
        }).ToList();
    }

    public async Task DeleteProductImageAsync(int productImageId)
    {
        var productImage =
            await _productImageRepository.GetByIdAsync(productImageId);

        if (productImage == null)
        {
            throw new NotFoundException(
                "Không tìm thấy hình ảnh sản phẩm.");
        }

        if (string.IsNullOrWhiteSpace(productImage.PublicId))
        {
            throw new InvalidOperationException(
                "Hình ảnh không có PublicId.");
        }

        // Xóa record và tạo job trong cùng transaction.
        await _unitOfWork.BeginTransactionAsync();

        try
        {
            await _productImageRepository.DeleteByIdAsync(productImageId);

            await _imageDeletionJobService.EnqueueDeletionAsync(
                productImage.PublicId);

            await _unitOfWork.SaveChangesAsync();

            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    public async Task ChangePrimaryImageAsync(
        int productImageId,
        int productId)
    {
        var productImage =
            await _productImageRepository.GetByIdAsync(productImageId);

        if (productImage == null)
        {
            throw new NotFoundException(
                "Không tìm thấy ảnh sản phẩm.");
        }

        if (productImage.ProductID != productId)
        {
            throw new BadRequestException(
                "Ảnh không thuộc sản phẩm này.");
        }

        if (productImage.IsPrimary)
        {
            return;
        }

        var currentPrimary =
            await _productImageRepository.GetPrimaryByProductIdAsync(
                productId);

        if (currentPrimary != null)
        {
            currentPrimary.IsPrimary = false;
        }

        productImage.IsPrimary = true;

        await _unitOfWork.SaveChangesAsync();
    }

    private async Task<ImageUploadCoreDto> UploadImagesCoreAsync(
        List<IFormFile> files,
        string folder)
    {
        var failedResults = new System.Collections.Concurrent.ConcurrentBag<FailedRes>();
        var uploadedResults = new System.Collections.Concurrent.ConcurrentBag<ImageUploadDto>();

        using var semaphore = new SemaphoreSlim(4);

        var tasks = files.Select(async (file, index) =>
        {
            await semaphore.WaitAsync();

            try
            {
                var result = await _cloudStorageService.UploadAsync(
                    file,
                    folder);

                uploadedResults.Add(new ImageUploadDto
                {
                    Index = index,
                    FileName = file.FileName,
                    ImageUrl = result.Url,
                    PublicId = result.PublicId
                });
            }
            catch (Exception ex)
            {
                failedResults.Add(new FailedRes
                {
                    FileName = file.FileName,
                    Message = ex.Message
                });
            }
            finally
            {
                semaphore.Release();
            }
        });

        await Task.WhenAll(tasks);

        return new ImageUploadCoreDto
        {
            imageUploadDtos = uploadedResults
                .OrderBy(x => x.Index)
                .ToList(),
            FailRes = failedResults.ToList()
        };
    }
}