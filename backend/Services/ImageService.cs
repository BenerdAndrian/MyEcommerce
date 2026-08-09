using System.Collections.Concurrent;
using ef;

public class ImageService : IImageService
{
    private readonly IProductImageRepository _productImageRepository;
    private readonly IProductRepository _productRepository;
    private readonly ICloudStorageService _cloudStorageService;
    private readonly IUnitOfWork _unitOfWork;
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

    public async Task<UploadProductImagesResponseDto> UploadProductImages(int productID, List<UploadProductImageDto> dto)
    {
        var isProductExist = await _productRepository.GetByIDAsync(productID);
        if (isProductExist == null) throw new NotFoundException("Không tìm thấy sản phẩm có ID này.");
        var failedRes = new ConcurrentBag<FailedUploadProductImageResDto>();
        var productImages = new ConcurrentBag<ProductImage>();
        var PublicIds = new ConcurrentBag<string>();
        using var semaphore = new SemaphoreSlim(4);
        // upload cloudinary
        //partial success
        var tasks = dto.Select(async (file, index) =>
        {
            await semaphore.WaitAsync();
            try
            {
                var imageUploadResponse = await _cloudStorageService.UploadAsync(file.Image);
                PublicIds.Add(imageUploadResponse.PublicId);
                //mapping dto -> entity
                var productImage = new ProductImage
                {
                    ProductID = productID,
                    ImageUrl = imageUploadResponse.Url,
                    PublicId = imageUploadResponse.PublicId,
                    IsPrimary = index == 0,
                    DisplayOrder = index
                };
                productImages.Add(productImage);
            }
            catch (Exception ex)
            {
                failedRes.Add(new FailedUploadProductImageResDto
                {
                    FileName = file.Image.FileName,
                    Message = ex.Message
                });
            }
            finally
            {
                semaphore.Release();
            }
        });


        await Task.WhenAll(tasks);

        var uploadedSuccess = new List<SuccessUploadProductImageResDto>();

        foreach (var image in productImages)
        {
            try
            {
                await _productImageRepository.AddAsync(image);

                uploadedSuccess.Add(new SuccessUploadProductImageResDto
                {
                    ProductImageID = image.ProductImageID,
                    ImageUrl = image.ImageUrl,
                    IsPrimary = image.IsPrimary
                });
            }
            catch (Exception ex)
            {
                await _cloudStorageService.DeleteAsync(image.PublicId);

                failedRes.Add(new FailedUploadProductImageResDto
                {
                    FileName = Path.GetFileName(image.ImageUrl),
                    Message = "Lưu database thất bại."
                });
            }
        }
        
         await _unitOfWork.SaveChangesAsync();

        return new UploadProductImagesResponseDto
        {
            Uploaded = uploadedSuccess,

            Failed = failedRes.ToList()
        };
    }

    public async Task DeleteProductImage(int productImageID)
    {
        var productImage = await _productImageRepository.GetByIDAsync(productImageID);
        if (productImage == null) throw new NotFoundException("Không tìm thấy hình ảnh.");
        var publicID = productImage.PublicId;
        //delete img on cloudinary
        if(publicID !=null)
        await _cloudStorageService.DeleteAsync(publicID);
        //delete record in db
        await _productImageRepository.DeleteByIdAsync(productImageID);
        await _unitOfWork.SaveChangesAsync();
    }

}