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
    {
        var account = new Account(options.Value.CloudName,
        options.Value.ApiKey,
        options.Value.ApiSecret);

        _cloudinary = new Cloudinary(account);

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
    
    public async Task<UploadImageToCloudDto> UploadAsync(IFormFile file,string folder)
    {
        if (file.Length == 0)
            throw new BadRequestException("File rỗng.");

        return await _retryPipeline.ExecuteAsync(async cancellationToken =>
        {
            await using var stream = file.OpenReadStream();

            var uploadParams = new ImageUploadParams
            {
                File = new FileDescription(file.FileName, stream),
                Folder = folder
            };

            var result = await _cloudinary.UploadAsync(uploadParams);

            if (result.Error != null)
            {
                throw new HttpRequestException(result.Error.Message);
            }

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

        await _cloudinary.DestroyAsync(deleteParams);
    }

}