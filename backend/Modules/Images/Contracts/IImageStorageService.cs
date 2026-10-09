namespace Infrastructure.Storage.Contracts;
//hàm dùng chung của các image
public interface IImageService
{
    Task<UploadImageToCloudDto> UploadAsync(
        IFormFile file,
        string folder);

    Task<ImageUploadCoreDto> UploadImagesAsync(
        List<IFormFile> files,
        string folder);
    Task<ImageUploadCoreDto> UploadImagesCore(List<IFormFile> files, string folder);
    Task DeleteAsync(string publicId);
    Task DeleteCoreAsync<T>(
    IBaseRepository<T> repository,
    int imageId
) where T : IImageEntity;
}