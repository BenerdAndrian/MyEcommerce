public interface IImageDeletionJobRepository
    : IBaseRepository<ImageDeletionJob>
{
    Task AddRangeAsync(
        IEnumerable<ImageDeletionJob> jobs);

    Task<List<ImageDeletionJob>>
        GetPendingJobsAsync(int batchSize);
}