using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Retry;

public class CloudStorageService : ICloudStorageService
{
    private readonly Cloudinary _cloudinary;
    private readonly ResiliencePipeline _retryPipeline; //dùng polly để retry
    public CloudStorageService(IOptions<CloudinarySettings> options)
        : this(new Cloudinary(new Account(options.Value.CloudName, options.Value.ApiKey, options.Value.ApiSecret)))
    {
    }

    internal CloudStorageService(Cloudinary client)
    {
        _cloudinary = client;

        //Polly configs
        _retryPipeline = new ResiliencePipelineBuilder()
     .AddRetry(new RetryStrategyOptions
     {
         MaxRetryAttempts = 3, 
         Delay = TimeSpan.FromSeconds(2), 

         BackoffType = DelayBackoffType.Exponential, 

         UseJitter = true, 

         ShouldHandle = new PredicateBuilder() 
             .Handle<HttpRequestException>()
             .Handle<TaskCanceledException>(),

         OnRetry = args =>
        {
            Console.WriteLine(
                $"Retry lần {args.AttemptNumber + 1}");

            return ValueTask.CompletedTask;
        }
     })

     .Build();
    }
    
    // Ảnh hiển thị trên web: chặn SVG (có thể chứa script), PDF, file khác trước khi gọi Cloudinary
    private static readonly HashSet<string> AllowedContentTypes =
        new(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/webp", "image/gif" };

    internal static void EnsureSupportedImage(IFormFile file)
    {
        if (file.Length == 0)
            throw new BadRequestException("File rỗng.");

        if (string.IsNullOrWhiteSpace(file.ContentType) || !AllowedContentTypes.Contains(file.ContentType))
            throw new BadRequestException($"File '{file.FileName}' không phải ảnh JPEG, PNG, WebP hoặc GIF.");
    }

    // Cloudinary trả lỗi trong kết quả (không ném): 5xx/429 = tạm thời → HttpRequestException (Polly retry);
    // còn lại (file hỏng, sai định dạng...) = lỗi của request → BadRequest, không retry
    internal static void EnsureUploaded(ImageUploadResult result, string fileName)
    {
        if (result.Error == null)
            return;

        var status = (int)result.StatusCode;
        if (status >= 500 || status == 429)
            throw new HttpRequestException(result.Error.Message);

        throw new BadRequestException($"Không tải được ảnh '{fileName}': {result.Error.Message}");
    }

    // "not found" = đã không còn trên cloud → coi như xóa xong (job outbox chạy lại được)
    internal static void EnsureDeleted(DeletionResult result, string publicId)
    {
        if (result.Error == null && result.Result is "ok" or "not found")
            return;

        throw new HttpRequestException(
            $"Cloudinary không xóa được {publicId}: {result.Error?.Message ?? result.Result ?? "không rõ kết quả"}");
    }

    public async Task<UploadImageToCloudDto> UploadAsync(IFormFile file,string folder)
    {
        EnsureSupportedImage(file);

        return await _retryPipeline.ExecuteAsync(async cancellationToken =>
        {
            await using var stream = file.OpenReadStream();

            var uploadParams = new ImageUploadParams
            {
                File = new FileDescription(file.FileName, stream),
                Folder = folder
            };

            var result = await _cloudinary.UploadAsync(uploadParams);

            EnsureUploaded(result, file.FileName);

            return new UploadImageToCloudDto
            {
                Url = result.SecureUrl.ToString(),
                PublicId = result.PublicId
            };
        });
    }


    public async Task DeleteAsync(string publicId)
    {
        var deleteParams = new DeletionParams(publicId);

        // Trước đây bỏ qua kết quả: Cloudinary báo lỗi thì job outbox vẫn Completed, ảnh mồ côi trên cloud
        EnsureDeleted(await _cloudinary.DestroyAsync(deleteParams), publicId);
    }

}
