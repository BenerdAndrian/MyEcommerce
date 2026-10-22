namespace Infrastructure.Storage.Contracts;
//hàm dùng chung của các image
public interface IImageService
{
    Task<ImageUploadCoreDto> UploadImagesCore(List<IFormFile> files, string folder);
}
