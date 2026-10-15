using Microsoft.AspNetCore.Http;

// Cloudinary giả cho AppHarness: lưu publicId trong bộ nhớ, áp cùng kiểm tra loại file như adapter thật.
public sealed class FakeCloudStorage : ICloudStorageService
{
    private int _sequence;

    public Dictionary<string, string> Stored { get; } = [];   // publicId -> url
    public List<string> Deleted { get; } = [];

    public Task<UploadImageToCloudDto> UploadAsync(IFormFile file, string folder)
    {
        CloudStorageService.EnsureSupportedImage(file);
        var publicId = $"{folder}/fake{Interlocked.Increment(ref _sequence)}";
        var url = $"https://img.invalid/{publicId}.png";
        Stored[publicId] = url;
        return Task.FromResult(new UploadImageToCloudDto { Url = url, PublicId = publicId });
    }

    public Task DeleteAsync(string publicId)
    {
        Stored.Remove(publicId);
        Deleted.Add(publicId);
        return Task.CompletedTask;
    }
}
