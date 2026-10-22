// Xử lý outbox ImageDeletionJob: lấy job đến hạn, xóa ảnh trên cloud,
// đánh dấu Completed hoặc Failed (retry backoff trong ImageDeletionJobService).
public class ImageDeletionOutboxWorker : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);
    private const int BatchSize = 20;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ImageDeletionOutboxWorker> _logger;

    public ImageDeletionOutboxWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<ImageDeletionOutboxWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessBatchAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Lỗi khi xử lý outbox xóa ảnh.");
            }

            await Task.Delay(PollInterval, stoppingToken);
        }
    }

    // internal: test gọi 1 lượt trực tiếp (không chờ vòng lặp 30 s)
    internal async Task ProcessBatchAsync(CancellationToken stoppingToken)
    {
        using var scope = _scopeFactory.CreateScope();

        var jobService = scope.ServiceProvider.GetRequiredService<IImageDeletionJobService>();
        var cloudStorageService = scope.ServiceProvider.GetRequiredService<ICloudStorageService>();

        var jobs = await jobService.GetDueJobsAsync(BatchSize);

        foreach (var job in jobs)
        {
            if (stoppingToken.IsCancellationRequested)
                return;

            await jobService.MarkProcessingAsync(job.Id);

            try
            {
                await cloudStorageService.DeleteAsync(job.PublicId);
                await jobService.MarkCompletedAsync(job.Id);
            }
            catch (Exception ex)
            {
                await jobService.MarkFailedAsync(job.Id, ex.Message);
            }
        }
    }
}
