using System.Collections.Concurrent;
using Infrastructure.Storage.Contracts;

// Hàm dùng chung cho mọi loại image (upload/xóa trên cloud + outbox xóa ảnh).
// Logic riêng của từng entity nằm ở service của module: ProductImageService,
// AfterSaleImageService, CampaignImageService, CommentImageService.
public class ImageService : IImageService
{
    private readonly ICloudStorageService _cloudStorageService;
    private readonly IImageDeletionJobService _imageDeletionJobService;
    private readonly IUnitOfWork _unitOfWork;

    public ImageService(
        ICloudStorageService cloudStorageService,
        IImageDeletionJobService imageDeletionJobService,
        IUnitOfWork unitOfWork)
    {
        _cloudStorageService = cloudStorageService;
        _imageDeletionJobService = imageDeletionJobService;
        _unitOfWork = unitOfWork;
    }

    public Task<UploadImageToCloudDto> UploadAsync(IFormFile file, string folder)
    {
        return _cloudStorageService.UploadAsync(file, folder);
    }

    public Task<ImageUploadCoreDto> UploadImagesAsync(List<IFormFile> files, string folder)
    {
        return UploadImagesCore(files, folder);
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

    public Task DeleteAsync(string publicId)
    {
        return _cloudStorageService.DeleteAsync(publicId);
    }

    public async Task<List<FailedDeleteImageOnStorage>> DeleteImagesCore(List<string> publicIds)
    {
        var failedRes = new ConcurrentBag<FailedDeleteImageOnStorage>();
        using var semaphore = new SemaphoreSlim(4);
        //partial success
        var tasks = publicIds.Select(async publicId =>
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

    // Xóa record image trong DB và tạo outbox job xóa ảnh trên cloud trong cùng transaction.
    public async Task DeleteCoreAsync<T>(
        IBaseRepository<T> repository,
        int imageId
    ) where T : IImageEntity
    {
        var image = await repository.GetByIdAsync(imageId);

        if (image == null)
            throw new NotFoundException("Không tìm thấy hình ảnh.");

        if (string.IsNullOrWhiteSpace(image.PublicId))
            throw new InvalidOperationException("Hình ảnh không có PublicId.");

        await _unitOfWork.BeginTransactionAsync();

        try
        {
            await repository.DeleteByIdAsync(imageId);

            await _imageDeletionJobService.EnqueueDeletionAsync(image.PublicId);

            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }
}
