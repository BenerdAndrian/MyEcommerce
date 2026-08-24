public interface ICloudStorageService
{
    public Task<UploadImageToCloudDto> UploadAsync(IFormFile file,string folder);
    public Task DeleteAsync(string publicId);
}