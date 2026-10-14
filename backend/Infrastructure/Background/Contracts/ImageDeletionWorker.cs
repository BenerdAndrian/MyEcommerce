using Polly;
using Polly.Retry;

public class ImageDeletionWorker : BackgroundService
{
    private readonly IImageDeletionQueue _queue;
    // Worker là singleton, ICloudStorageService là scoped -> tạo scope cho mỗi job
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ResiliencePipeline _retryPipeline;

    public ImageDeletionWorker(
        IImageDeletionQueue queue,
        IServiceScopeFactory scopeFactory)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;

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
                using var scope = _scopeFactory.CreateScope();

                var cloudStorageService =
                    scope.ServiceProvider.GetRequiredService<ICloudStorageService>();

                await _retryPipeline.ExecuteAsync(
                    async cancellationToken =>
                    {
                        await cloudStorageService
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