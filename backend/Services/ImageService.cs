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

    public async Task<ImageUploadCoreDto> UploadImagesCore(List<IFormFile> files, string folder)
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
                var imageUploadResponse = await _cloudStorageService.UploadAsync(file, folder);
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
    public async Task<List<FailedDeleteImageOnStorage>> DeleteImagesCore(List<string> publicIds)
    {
        var failedRes = new ConcurrentBag<FailedDeleteImageOnStorage>();
        using var semaphore = new SemaphoreSlim(4);
        // upload cloudinary
        //partial success
        var tasks = publicIds.Select(async (publicId, index) =>
        {
            await semaphore.WaitAsync();
            try
            {
                await _cloudStorageService.DeleteAsync(publicId);
            }
            catch (Exception ex)
            {
                failedRes.Add(new FailedDeleteImageOnStorage
                {
                    PublicId = publicId,
                    Message = ex.Message
                });
            }
            finally
            {
                semaphore.Release();
            }
        });


        await Task.WhenAll(tasks);

        return failedRes.ToList();
    }

    public async Task DeleteCampaignImage(int campaignImageId)
{
    var campaignImage =
        await _campaignImage.GetByIdAsync(campaignImageId);

    if (campaignImage == null)
        throw new NotFoundException("Không tìm thấy hình ảnh campaign.");

   
        await _unitOfWork.BeginTransactionAsync();

    try
    {
        // 1. Xóa CampaignImage khỏi DB
        await _campaignImageRepository
            .DeleteImageByCampaignImageId(campaignImageId);

        // 2. Tạo Outbox Job trong cùng transaction
        var imageDeletionJob = new ImageDeletionJob
        {
            PublicId = campaignImage.PublicId,
            CreatedAt = DateTime.UtcNow,
            RetryCount = 0
        };

        await _imageDeletionJobRepository.AddAsync(imageDeletionJob);

        // 3. Commit cả 2 thay đổi cùng lúc
        await _unitOfWork.SaveChangesAsync();

        await _unitOfWork.CommitTransactionAsync();
    }
    catch
    {
        await _unitOfWork.RollbackTransactionAsync();
        throw;
    }
}

    public async Task DeleteCampaignImages(
    int campaignId,
    List<string> publicIds)
{
    var campaign =
        await _campaignRepository.GetById(campaignId);

    if (campaign == null)
        throw new NotFoundException("Không tìm thấy chiến dịch.");

    
        await _unitOfWork.BeginTransactionAsync();

    try
    {
        // 1. Xóa toàn bộ CampaignImage
        await _campaignImageRepository
            .DeleteAllImageByCampaignId(campaignId);

        // 2. Tạo Job cho từng ảnh
        var imageDeletionJobs = publicIds.Select(publicId =>
            new ImageDeletionJob
            {
                PublicId = publicId,
                CreatedAt = DateTime.UtcNow,
                RetryCount = 0
            });

        await _imageDeletionJobRepository
            .AddRangeAsync(imageDeletionJobs);

        // 3. Commit
        await _unitOfWork.SaveChangesAsync();

        await _unitOfWork.CommitTransactionAsync();
    }
    catch
    {
        await _unitOfWork.RollbackTransactionAsync();
        throw;
    }
}

    public async Task DeleteCommentImage(int commentImageId)
{
    var commentImage =
        await _commentImageRepository.GetByIdAsync(commentImageId);

    if (commentImage == null)
        throw new NotFoundException("Không tìm thấy hình ảnh comment.");

 
        await _unitOfWork.BeginTransactionAsync();

    try
    {
        // 1. Xóa DB
        await _commentImageRepository.DeleteByIdAsync(commentImageId);

        // 2. Tạo outbox job
        var job = new ImageDeletionJob
        {
            PublicId = commentImage.PublicId,
            CreatedAt = DateTime.UtcNow,
            RetryCount = 0
        };

        await _imageDeletionJobRepository.AddAsync(job);

        // 3. Commit cả hai
        await _unitOfWork.SaveChangesAsync();
        await _unitOfWork.CommitTransactionAsync();
    }
    catch
    {
        await _unitOfWork.RollbackTransactionAsync();
        throw;
    }
}
public async Task DeleteCoreAsync<T>(
    IBaseRepository<T> repository,
    int imageId
) where T : class, IImageEntity
{
    var image = await repository.GetByIdAsync(imageId);

    if (image == null)
        throw new NotFoundException("Không tìm thấy hình ảnh.");

    if (string.IsNullOrWhiteSpace(image.PublicId))
        throw new InvalidOperationException("Hình ảnh không có PublicId.");

    await _unitOfWork.BeginTransactionAsync();

    try
    {
        // 1. Xóa record image khỏi DB
        await repository.DeleteByIdAsync(imageId);

        // 2. Tạo outbox job để xóa Cloudinary
        var job = new ImageDeletionJob
        {
            PublicId = image.PublicId,
            CreatedAt = DateTime.UtcNow,
            RetryCount = 0
        };

        await _imageDeletionJobRepository.AddAsync(job);

        // 3. Commit DB transaction
        await _unitOfWork.SaveChangesAsync();
        await _unitOfWork.CommitTransactionAsync();
    }
    catch
    {
        await _unitOfWork.RollbackTransactionAsync();
        throw;
    }
}
    public async Task<UploadImagesResponseDto> UploadCampaignImagesAsync(int CampaignId, IFormFile file, string folder)
    {

        var files = new List<IFormFile>()
        {
            file
        };

        // 1. Upload Cloudinary
        var imageUploadResults =
            await UploadImagesCore(files, folder);

        // 2. Những file upload Cloudinary thất bại
        var failedRes = imageUploadResults.FailRes
            .Select(x => new FailedUploadResDto
            {
                FileName = x.FileName,
                Message = x.Message
            })
            .ToList();

        // 3. Mapping ảnh upload thành công -> ProductImage
        var CampaignImage = imageUploadResults.imageUploadDtos
            .OrderBy(x => x.Index)
            .Select((image, index) => new CampaignImage
            {
                CampaignId = CampaignId,
                ImageUrl = image.ImageUrl,
                PublicId = image.PublicId,
            })
            .ToList();

        // 4. Add vào DbContext
        
        await _campaignImageRepository.AddRangeAsync(CampaignImage);
        

        // 5. Save DB
        try
        {
            await _unitOfWork.SaveChangesAsync();
        }
        catch
        {
            // DB thất bại
            // → xóa các ảnh đã upload lên Cloudinary

            foreach (var image in CampaignImage)
            {
                await _cloudStorageService
                    .DeleteAsync(image.PublicId);
            }

            throw;
        }

        // 6. Chỉ tạo Uploaded sau khi DB save thành công
        var uploadedSuccess = CampaignImage
            .Select(image =>
                _mapper.Map<SuccessUploadResDto>(image))
            .ToList();

        return new UploadImagesResponseDto
        {
            Uploaded = uploadedSuccess,
            Failed = failedRes
        };
    }

    public async Task<UploadImagesResponseDto> UploadCommentImagesAsync(int commentId, List<IFormFile> files, string folder)
    {
        // 1. Upload Cloudinary
        var imageUploadResults =
            await UploadImagesCore(files, folder);

        // 2. Những file upload Cloudinary thất bại
        var failedRes = imageUploadResults.FailRes
            .Select(x => new FailedUploadResDto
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
                _mapper.Map<SuccessUploadResDto>(image))
            .ToList();

        return new UploadImagesResponseDto
        {
            Uploaded = uploadedSuccess,
            Failed = failedRes
        };
    }

   public async Task<AfterSalesDto> CreateReturnRequestAsync(
    ReturnRequestModel request,
    CancellationToken cancellationToken)
{
    // ============================================================
    // 1. GET CURRENT USER
    // ============================================================

    var userId = _currentUserService.UserId;


    // ============================================================
    // 2. GET ORDER
    // ============================================================

    var order =
        await _orderRepository.GetByIdAsync(
            request.OrderId);

    if (order == null)
        throw new NotFoundException(
            "Không tìm thấy order.");


    // ============================================================
    // 3. CHECK ORDER OWNERSHIP
    // ============================================================

    if (order.UserId != userId)
        throw new BadRequestException(
            "Order không thuộc về người dùng hiện tại.");


    // ============================================================
    // 4. GET ORDER ITEM
    // ============================================================

    var orderItem =
        order.OrderItems.FirstOrDefault(x =>
            x.Id == request.OrderItemId &&
            x.ProductVariantId == request.ProductVariantId);

    if (orderItem == null)
        throw new NotFoundException(
            "OrderItem không thuộc order hoặc ProductVariant không khớp.");


    // ============================================================
    // 5. VALIDATE QUANTITY
    // ============================================================

    if (request.Quantity <= 0)
        throw new BadRequestException(
            "Số lượng đổi trả phải lớn hơn 0.");

    if (request.Quantity > orderItem.Quantity)
        throw new BadRequestException(
            "Số lượng đổi trả không được lớn hơn số lượng đã mua.");


    // ============================================================
    // 6. VALIDATE ORDER STATUS
    // ============================================================

    // TODO:
    // Kiểm tra OrderStatus / OrderItemStatus
    // phải ở trạng thái cho phép return.


    // ============================================================
    // 7. CHECK EXISTING AFTER-SALES QUANTITY
    // ============================================================

    // TODO:
    // Lấy tổng quantity đã được return/exchange/request
    // của OrderItem này.
    //
    // totalRequestedQuantity + request.Quantity
    //     <= orderItem.Quantity


    // ============================================================
    // 8. CREATE AFTER-SALES
    // ============================================================

    var returnRequest = new AfterSales
    {
        UserId = userId,
        OrderId = order.Id,

        AfterSaleType = AfterSaleType.Return,

        ReturnReason = request.Reason,
        Note = request.Note,

        RequestedAt = DateTime.UtcNow,

        Items =
        [
            new AfterSalesItem
            {
                OrderItemId = orderItem.Id,
                ProductVariantId = orderItem.ProductVariantId,
                ReturnQuantity = request.Quantity
            }
        ]
    };


    // ============================================================
    // 9. SAVE AFTER-SALES
    // ============================================================

    await _afterSalesRepository.AddAsync(returnRequest);

    await _unitOfWork.SaveChangesAsync();


    // ============================================================
    // 10. UPLOAD IMAGES
    // ============================================================

    if (request.ImageFiles != null &&
        request.ImageFiles.Any())
    {
        await _imageService.UploadAfterSaleImagesAsync(
            returnRequest.Id,
            request.ImageFiles,
            "AfterSaleImages");
    }


    // ============================================================
    // 11. RETURN DTO
    // ============================================================

    return _mapper.Map<AfterSalesDto>(returnRequest);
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
            await UploadImagesCore(images, folder);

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