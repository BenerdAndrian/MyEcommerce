
using AutoMapper;
using Infrastructure.Storage.Contracts;
using Microsoft.AspNetCore.Http;

public class AfterSaleImageService : IAftersaleImageService
{
    private readonly IAfterSaleImageRepository _afterSaleImageRepository;
    private readonly IImageService _imageService;
    private readonly ICloudStorageService _cloudStorageService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public AfterSaleImageService(
        IAfterSaleImageRepository afterSaleImageRepository,
        IImageService imageService,
        ICloudStorageService cloudStorageService,
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
        _afterSaleImageRepository = afterSaleImageRepository;
        _imageService = imageService;
        _cloudStorageService = cloudStorageService;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

   
public async Task<UploadImagesResponseDto> UploadAfterSaleImagesAsync(
    int afterSaleId,
    List<IFormFile> files,
    string folder)
{
    if (files is not { Count: > 0 })
    {
        return new UploadImagesResponseDto
        {
            Uploaded = new List<SuccessUploadResDto>(),
            Failed = new List<FailedUploadResDto>()
        };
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

    // 3. Mapping ảnh upload thành công -> AfterSaleImage
    var afterSaleImages = imageUploadResults.imageUploadDtos
        .OrderBy(x => x.Index)
        .Select(image => new AfterSaleImages
        {
            AfterSaleId = afterSaleId,
            ImageUrl = image.ImageUrl,
            PublicId = image.PublicId
        })
        .ToList();

    // Không có ảnh upload thành công
    if (afterSaleImages.Count == 0)
    {
        return new UploadImagesResponseDto
        {
            Uploaded = new List<SuccessUploadResDto>(),
            Failed = failedRes
        };
    }

    try
    {
        // 4. Add vào DbContext
        await _afterSaleImageRepository.AddRangeAsync(afterSaleImages);

        // 5. Save DB
        await _unitOfWork.SaveChangesAsync();
    }
    catch
    {
        // DB thất bại
        // -> Xóa các ảnh đã upload lên Cloudinary
        foreach (var image in afterSaleImages)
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

    // 6. Chỉ tạo Uploaded sau khi DB save thành công
    var uploadedSuccess = afterSaleImages
        .Select(image => new SuccessUploadResDto
        {
            CommentImageId = image.Id,
            ImageUrl = image.ImageUrl,
            PublicId = image.PublicId
        })
        .ToList();

    return new UploadImagesResponseDto
    {
        Uploaded = uploadedSuccess,
        Failed = failedRes
    };
}

   
}