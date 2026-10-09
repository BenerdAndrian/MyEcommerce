using System;
using System.Collections.Generic;
using System.Threading.Tasks;

public interface IImageDeletionJobRepository
    : IBaseRepository<ImageDeletionJob>
{
    Task<List<ImageDeletionJob>> GetDueJobsAsync(
        DateTime utcNow,
        int batchSize);

    Task<ImageDeletionJob?> GetByPublicIdAsync(
        string publicId);
}