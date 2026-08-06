public interface ICloudStorageService
{
    public Task<UploadImageToCloudDto> UploadAsync(IFormFile file);
    public Task DeleteAsync(string publicId);
}