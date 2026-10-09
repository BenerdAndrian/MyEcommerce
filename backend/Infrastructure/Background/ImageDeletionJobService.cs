using Microsoft.EntityFrameworkCore;

public class ImageDeletionJobService : IImageDeletionJobService
{
    private readonly IImageDeletionJobRepository _imageDeletionJobRepository;
    private readonly IUnitOfWork _unitOfWork;

    private const int DefaultMaxRetries = 5;
    private const int ProcessingLockMinutes = 5;

    public ImageDeletionJobService(
        IImageDeletionJobRepository imageDeletionJobRepository,
        IUnitOfWork unitOfWork)
    {
        _imageDeletionJobRepository = imageDeletionJobRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task EnqueueDeletionAsync(string publicId)
    {
        if (string.IsNullOrWhiteSpace(publicId))
        {
            throw new ArgumentException(
                "PublicId cannot be empty.",
                nameof(publicId));
        }

        var existingJob =
            await _imageDeletionJobRepository.GetByPublicIdAsync(
                publicId.Trim());

        // Tránh tạo thêm job nếu job đang chờ hoặc đã xử lý thành công.
        if (existingJob != null &&
            existingJob.Status != ImageDeletionJobStatus.Failed)
        {
            return;
        }

        var job = new ImageDeletionJob
        {
            PublicId = publicId.Trim(),
            CreatedAt = DateTime.UtcNow,
            RetryCount = 0,
            Status = ImageDeletionJobStatus.Pending,
            NextRetryAt = null,
            ProcessedAt = null,
            LastError = null,
            LockedUntil = null
        };

        await _imageDeletionJobRepository.AddAsync(job);
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task<List<ImageDeletionJob>> GetDueJobsAsync(
        int batchSize = 20)
    {
        if (batchSize <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(batchSize),
                "Batch size must be greater than zero.");
        }

        return await _imageDeletionJobRepository.GetDueJobsAsync(
            DateTime.UtcNow,
            batchSize);
    }

    public async Task MarkProcessingAsync(int jobId)
    {
        var job = await GetJobOrThrowAsync(jobId);

        if (job.Status == ImageDeletionJobStatus.Completed)
        {
            return;
        }

        job.Status = ImageDeletionJobStatus.Processing;
        job.LockedUntil = DateTime.UtcNow.AddMinutes(
            ProcessingLockMinutes);

        job.LastError = null;

        await _unitOfWork.SaveChangesAsync();
    }

    public async Task MarkCompletedAsync(int jobId)
    {
        var job = await GetJobOrThrowAsync(jobId);

        job.Status = ImageDeletionJobStatus.Completed;
        job.ProcessedAt = DateTime.UtcNow;
        job.NextRetryAt = null;
        job.LockedUntil = null;
        job.LastError = null;

        await _unitOfWork.SaveChangesAsync();
    }

    public async Task MarkFailedAsync(
        int jobId,
        string error,
        int maxRetries = DefaultMaxRetries)
    {
        var job = await GetJobOrThrowAsync(jobId);

        if (job.Status == ImageDeletionJobStatus.Completed)
        {
            return;
        }

        job.RetryCount++;
        job.LastError = TruncateError(error);

        job.LockedUntil = null;
        job.ProcessedAt = null;

        if (job.RetryCount >= maxRetries)
        {
            job.Status = ImageDeletionJobStatus.Failed;
            job.NextRetryAt = null;
        }
        else
        {
            job.Status = ImageDeletionJobStatus.Pending;

            // Exponential backoff: 30s, 60s, 120s, 240s...
            var delaySeconds = Math.Min(
                30 * Math.Pow(2, job.RetryCount - 1),
                3600);

            job.NextRetryAt = DateTime.UtcNow.AddSeconds(
                delaySeconds);
        }

        await _unitOfWork.SaveChangesAsync();
    }

    private async Task<ImageDeletionJob> GetJobOrThrowAsync(int jobId)
    {
        var job = await _imageDeletionJobRepository.GetByIdAsync(jobId);

        if (job == null)
        {
            throw new KeyNotFoundException(
                $"Image deletion job with ID {jobId} was not found.");
        }

        return job;
    }

    private static string TruncateError(string? error)
    {
        if (string.IsNullOrWhiteSpace(error))
        {
            return "Unknown error occurred while deleting the image.";
        }

        const int maxLength = 2000;

        return error.Length <= maxLength
            ? error
            : error[..maxLength];
    }
}