using es;
using Features.Marketing.Campaigns.Contracts;
using Infrastructure.Storage.Contracts;

public class CampaignImageService : ICampaignImageService
{
    private readonly ICampaignImageRepository _campaignImageRepository;
    private readonly IImageService _imageService;
    private readonly ICloudStorageService _cloudStorageService;
    private readonly IImageDeletionJobService _imageDeletionJobService;
    private readonly IUnitOfWork _unitOfWork;

    public CampaignImageService(
        ICampaignImageRepository campaignImageRepository,
        IImageService imageService,
        ICloudStorageService cloudStorageService,
        IImageDeletionJobService imageDeletionJobService,
        IUnitOfWork unitOfWork)
    {
        _campaignImageRepository = campaignImageRepository;
        _imageService = imageService;
        _cloudStorageService = cloudStorageService;
        _imageDeletionJobService = imageDeletionJobService;
        _unitOfWork = unitOfWork;
    }

    public async Task<UploadImagesResponseDto> UploadCampaignImageAsync(
        int campaignId,
        AddCampaignImageDto dto,
        string folder)
    {
        // 1. Upload Cloudinary
        var imageUploadResults =
            await _imageService.UploadImagesCore([dto.Image], folder);

        // 2. Những file upload Cloudinary thất bại
        var failedRes = imageUploadResults.FailRes
            .Select(x => new FailedUploadResDto
            {
                FileName = x.FileName,
                Message = x.Message
            })
            .ToList();

        // 3. Mapping ảnh upload thành công -> CampaignImage
        var campaignImages = imageUploadResults.imageUploadDtos
            .OrderBy(x => x.Index)
            .Select(image => new CampaignImage
            {
                CampaignId = campaignId,
                ImageUrl = image.ImageUrl,
                PublicId = image.PublicId,
                Title = string.IsNullOrWhiteSpace(dto.ImageTitle)
                    ? image.FileName
                    : dto.ImageTitle.Trim(),
                Description = dto.Description,
                UploadedAt = DateTime.UtcNow
            })
            .ToList();

        if (campaignImages.Count == 0)
        {
            return new UploadImagesResponseDto
            {
                Uploaded = [],
                Failed = failedRes
            };
        }

        // 4. Save DB
        try
        {
            foreach (var image in campaignImages)
            {
                await _campaignImageRepository.AddAsync(image);
            }

            await _unitOfWork.SaveChangesAsync();
        }
        catch
        {
            // DB thất bại → xóa các ảnh đã upload lên Cloudinary
            foreach (var image in campaignImages)
            {
                try
                {
                    await _cloudStorageService.DeleteAsync(image.PublicId);
                }
                catch
                {
                    // Không ghi đè exception gốc từ database
                }
            }

            throw;
        }

        // 5. Chỉ tạo Uploaded sau khi DB save thành công
        return new UploadImagesResponseDto
        {
            Uploaded = campaignImages
                .Select(image => new SuccessUploadResDto
                {
                    CommentImageId = image.Id,
                    ImageUrl = image.ImageUrl,
                    PublicId = image.PublicId
                })
                .ToList(),
            Failed = failedRes
        };
    }

    // Xóa record CampaignImage và tạo outbox job xóa ảnh trên Cloudinary trong cùng transaction.
    public async Task DeleteCampaignImageAsync(int campaignImageId)
    {
        var campaignImage =
            await _campaignImageRepository.GetCampaignImageByIdAsync(campaignImageId);

        if (campaignImage == null)
            throw new NotFoundException("Không tìm thấy hình ảnh campaign.");

        await _unitOfWork.BeginTransactionAsync();

        try
        {
            await _campaignImageRepository
                .DeleteImageByCampaignImageIdAsync(campaignImageId);

            await _imageDeletionJobService.EnqueueDeletionAsync(
                campaignImage.PublicId);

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
