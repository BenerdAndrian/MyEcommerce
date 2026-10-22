using System.Collections.Concurrent;
using Infrastructure.Storage.Contracts;

// Hàm dùng chung cho mọi loại image: upload nhiều file lên cloud. Xóa ảnh luôn qua outbox
// (IImageDeletionJobService.EnqueueDeletionAsync) trong service của từng module: ProductImageService,
// AfterSaleImageService, CampaignImageService, CommentImageService.
public class ImageService : IImageService
{
    private readonly ICloudStorageService _cloudStorageService;

    public ImageService(ICloudStorageService cloudStorageService)
    {
        _cloudStorageService = cloudStorageService;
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
}
