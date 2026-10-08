using Polly;
using Polly.Retry;

public class ImageDeletionWorker : BackgroundService
{
    private readonly IImageDeletionQueue _queue;
    private readonly ICloudStorageService _cloudStorageService;
    private readonly ResiliencePipeline _retryPipeline;

    public ImageDeletionWorker(
        IImageDeletionQueue queue,
        ICloudStorageService cloudStorageService)
    {
        _queue = queue;
        _cloudStorageService = cloudStorageService;

        _retryPipeline =
            new ResiliencePipelineBuilder()
                .AddRetry(new RetryStrategyOptions
                {
                    MaxRetryAttempts = 5,
                    Delay = TimeSpan.FromSeconds(2),
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true
                })
                .Build();
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var job = await _queue.DequeueAsync(
                stoppingToken);

            try
            {
                await _retryPipeline.ExecuteAsync(
                    async cancellationToken =>
                    {
                        await _cloudStorageService
                            .DeleteAsync(job.PublicId);
                    },
                    stoppingToken);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(
                    $"Không thể xóa image {job.PublicId}: {ex.Message}");
            }
        }
    }
}