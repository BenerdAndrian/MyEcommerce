using System.Collections.Concurrent;
using AutoMapper;
using ef;
using es;

public class ImageService : IImageService
{
    private readonly IProductImageRepository _productImageRepository;
    private readonly IProductRepository _productRepository;
    private readonly ICommentImageRepository _commentImageRepository;
    private readonly ICloudStorageService _cloudStorageService;
    private readonly IUnitOfWork _unitOfWork;

    private readonly IMapper _mapper;
    public ImageService(IProductImageRepository productImageRepository, IProductRepository productRepository, ICloudStorageService cloudStorageService, IUnitOfWork unitOfWork)
    {
        _productImageRepository = productImageRepository;
        _productRepository = productRepository;
        _cloudStorageService = cloudStorageService;
        _unitOfWork = unitOfWork;
    }

    public async Task<List<UploadImageToCloudDto>> GetProductImages(int productID)
    {
        var images = await _productImageRepository.GetProductImgByIDAsync(productID);
        var imagesResponse = new List<UploadImageToCloudDto>();
        foreach (var image in images)
        {
            imagesResponse.Add(new UploadImageToCloudDto { IsPrimary = image.IsPrimary, Url = image.ImageUrl, PublicId = image.PublicId });
        }
        return imagesResponse;
    }

    public async Task ChangePrimaryImg(int productImageID, int productID)
    {
        var productImg = await _productImageRepository.GetByIDAsync(productImageID);

        if (productImg == null)
            throw new NotFoundException("Không tìm thấy ảnh sản phẩm.");

        if (productImg.ProductID != productID)
            throw new BadRequestException("Ảnh không thuộc sản phẩm này.");

        if (productImg.IsPrimary)
            return;

        var primaryImg = await _productImageRepository.GetPrimaryByProductIdAsync(productID);

        if (primaryImg != null)
            primaryImg.IsPrimary = false;

        productImg.IsPrimary = true;

        await _unitOfWork.SaveChangesAsync();
    }
    public async Task<ImageUploadCoreDto> UploadImagesCore(List<IFormFile> files,string folder)
    {
        var failedRes = new ConcurrentBag<FailedRes>();
        var imageUploads = new ConcurrentBag<ImageUploadDto>();
        using var semaphore = new SemaphoreSlim(4);
        // upload cloudinary
        //partial success
        var tasks = files.Select(async (file, index) =>
        {
            await semaphore.WaitAsync();
            try
            {
                var imageUploadResponse = await _cloudStorageService.UploadAsync(file,folder);
                imageUploads.Add(new ImageUploadDto
                {
                    Index = index,
                    FileName = file.FileName,
                    ImageUrl = imageUploadResponse.Url,
                    PublicId = imageUploadResponse.PublicId
                });
            }
            catch (Exception ex)
            {
                failedRes.Add(new FailedRes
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
            imageUploadDtos = imageUploads.OrderBy(x => x.Index).ToList(),
            FailRes = failedRes.ToList()
        };
    }

    public async Task DeleteCommentImage(int commentImageId, string publicId)
    {
        await _commentImageRepository.DeleteByIdAsync(commentImageId);
        try
        {
            await _unitOfWork.SaveChangesAsync();
        }
        catch
        {
            await _cloudStorageService
                      .DeleteAsync(publicId);
            throw;
        }
    }

    public async Task<UploadCommentImagesResponseDto> UploadCommentImagesAsync(int commentId, List<IFormFile> files,string folder)
    {
        // 1. Upload Cloudinary
        var imageUploadResults =
            await UploadImagesCore(files,folder);

        // 2. Những file upload Cloudinary thất bại
        var failedRes = imageUploadResults.FailRes
            .Select(x => new FailedUploadCommentImageResDto
            {
                FileName = x.FileName,
                Message = x.Message
            })
            .ToList();

        // 3. Mapping ảnh upload thành công -> ProductImage
        var commentImages = imageUploadResults.imageUploadDtos
            .OrderBy(x => x.Index)
            .Select((image, index) => new CommentImage
            {
                CommentId = commentId,
                ImageUrl = image.ImageUrl,
                PublicId = image.PublicId,
            })
            .ToList();

        // 4. Add vào DbContext
        foreach (var image in commentImages)
        {
            await _commentImageRepository.AddAsync(image);
        }

        // 5. Save DB
        try
        {
            await _unitOfWork.SaveChangesAsync();
        }
        catch
        {
            // DB thất bại
            // → xóa các ảnh đã upload lên Cloudinary

            foreach (var image in commentImages)
            {
                await _cloudStorageService
                    .DeleteAsync(image.PublicId);
            }

            throw;
        }

        // 6. Chỉ tạo Uploaded sau khi DB save thành công
        var uploadedSuccess = commentImages
            .Select(image =>
                _mapper.Map<SuccessUploadCommentImageResDto>(image))
            .ToList();

        return new UploadCommentImagesResponseDto
        {
            Uploaded = uploadedSuccess,
            Failed = failedRes
        };
    }

    public async Task<UploadProductImagesResponseDto> UploadProductImages(
       int productID,
       List<UploadProductImageDto> dto,
       string folder)
    {
        var product = await _productRepository.GetByIDAsync(productID);

        if (product == null)
            throw new NotFoundException(
                "Không tìm thấy sản phẩm có ID này.");

        var images = dto
            .Select(x => x.Image)
            .ToList();

        // 1. Upload Cloudinary
        var imageUploadResults =
            await UploadImagesCore(images,folder);

        // 2. Những file upload Cloudinary thất bại
        var failedRes = imageUploadResults.FailRes
            .Select(x => new FailedUploadProductImageResDto
            {
                FileName = x.FileName,
                Message = x.Message
            })
            .ToList();

        // 3. Mapping ảnh upload thành công -> ProductImage
        var productImages = imageUploadResults.imageUploadDtos
            .OrderBy(x => x.Index)
            .Select((image, index) => new ProductImage
            {
                ProductID = productID,
                ImageUrl = image.ImageUrl,
                PublicId = image.PublicId,

                // Ảnh upload thành công đầu tiên
                // sẽ là ảnh primary
                IsPrimary = index == 0,

                DisplayOrder = index
            })
            .ToList();

        // 4. Add vào DbContext
        foreach (var image in productImages)
        {
            await _productImageRepository.AddAsync(image);
        }

        // 5. Save DB
        try
        {
            await _unitOfWork.SaveChangesAsync();
        }
        catch
        {
            // DB thất bại
            // → xóa các ảnh đã upload lên Cloudinary

            foreach (var image in productImages)
            {
                await _cloudStorageService
                    .DeleteAsync(image.PublicId);
            }

            throw;
        }

        // 6. Chỉ tạo Uploaded sau khi DB save thành công
        var uploadedSuccess = productImages
            .Select(image =>
                _mapper.Map<SuccessUploadProductImageResDto>(image))
            .ToList();

        return new UploadProductImagesResponseDto
        {
            Uploaded = uploadedSuccess,
            Failed = failedRes
        };
    }


    public async Task DeleteProductImage(int productImageID)
    {
        var productImage = await _productImageRepository.GetByIDAsync(productImageID);
        if (productImage == null) throw new NotFoundException("Không tìm thấy hình ảnh.");
        var publicID = productImage.PublicId;
        //delete img on cloudinary
        if (publicID != null)
            await _cloudStorageService.DeleteAsync(publicID);
        //delete record in db
        await _productImageRepository.DeleteByIdAsync(productImageID);
        await _unitOfWork.SaveChangesAsync();
    }

}