using System;
using System.Collections.Generic;
using System.Threading.Tasks;

public interface IImageDeletionJobService
{
    Task EnqueueDeletionAsync(string publicId);

    Task<List<ImageDeletionJob>> GetDueJobsAsync(
        int batchSize = 20);

    Task MarkProcessingAsync(int jobId);

    Task MarkCompletedAsync(int jobId);

    Task MarkFailedAsync(
        int jobId,
        string error,
        int maxRetries = 5);
}