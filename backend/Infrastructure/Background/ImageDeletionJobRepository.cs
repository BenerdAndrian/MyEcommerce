using ef;
using Microsoft.EntityFrameworkCore;

public class ImageDeletionJobRepository
    : BaseRepository<ImageDeletionJob>,
      IImageDeletionJobRepository
{
    private readonly StoreDbContext _context;

    public ImageDeletionJobRepository(StoreDbContext context)
        : base(context)
    {
        _context = context;
    }

    public async Task<List<ImageDeletionJob>> GetDueJobsAsync(
        DateTime utcNow,
        int batchSize)
    {
        return await _context.ImageDeletionJobs
            .Where(x =>
                (
                    x.Status == ImageDeletionJobStatus.Pending &&
                    (x.NextRetryAt == null ||
                     x.NextRetryAt <= utcNow)
                )
                ||
                (
                    x.Status == ImageDeletionJobStatus.Processing &&
                    x.LockedUntil != null &&
                    x.LockedUntil <= utcNow
                ))
            .OrderBy(x => x.CreatedAt)
            .Take(batchSize)
            .ToListAsync();
    }

    public async Task<ImageDeletionJob?> GetByPublicIdAsync(
        string publicId)
    {
        return await _context.ImageDeletionJobs
            .FirstOrDefaultAsync(x => x.PublicId == publicId);
    }
}