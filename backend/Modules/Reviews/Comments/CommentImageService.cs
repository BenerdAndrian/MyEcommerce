using es;
using Features.Comments.Contracts;
using Infrastructure.Storage.Contracts;

public class CommentImageService : ICommentImageService
{
    private readonly ICommentImageRepository _commentImageRepository;
    private readonly IImageService _imageService;
    private readonly ICloudStorageService _cloudStorageService;
    private readonly IUnitOfWork _unitOfWork;

    public CommentImageService(
        ICommentImageRepository commentImageRepository,
        IImageService imageService,
        ICloudStorageService cloudStorageService,
        IUnitOfWork unitOfWork)
    {
        _commentImageRepository = commentImageRepository;
        _imageService = imageService;
        _cloudStorageService = cloudStorageService;
        _unitOfWork = unitOfWork;
    }

    public async Task<UploadImagesResponseDto> UploadCommentImagesAsync(
        int commentId,
        List<IFormFile> files,
        string folder)
    {
        if (files is not { Count: > 0 })
        {
            return new UploadImagesResponseDto();
        }

        // 1. Upload Cloudinary
        var imageUploadResults =
            await _imageService.UploadImagesCore(files, folder);

        // 2. Những file upload Cloudinary thất bại
        var failedRes = imageUploadResults.FailRes
            .Select(x => new FailedUploadResDto
            {
                FileName = x.FileName,
                Message = x.Message
            })
            .ToList();

        // 3. Mapping ảnh upload thành công -> CommentImage
        var commentImages = imageUploadResults.imageUploadDtos
            .OrderBy(x => x.Index)
            .Select(image => new CommentImage
            {
                CommentId = commentId,
                ImageUrl = image.ImageUrl,
                PublicId = image.PublicId,
            })
            .ToList();

        if (commentImages.Count == 0)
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
            foreach (var image in commentImages)
            {
                await _commentImageRepository.AddAsync(image);
            }

            await _unitOfWork.SaveChangesAsync();
        }
        catch
        {
            // DB thất bại → xóa các ảnh đã upload lên Cloudinary
            foreach (var image in commentImages)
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
            Uploaded = commentImages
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
}
