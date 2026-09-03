using ef;
using Microsoft.EntityFrameworkCore;

public class ImageDeletionJobRepository
    : BaseRepository<ImageDeletionJob>,
      IImageDeletionJobRepository
{
    private readonly StoreDbContext _context;

    public ImageDeletionJobRepository(
        StoreDbContext context)
        : base(context)
    {
       
    }

    public async Task AddRangeAsync(
        IEnumerable<ImageDeletionJob> jobs)
    {
        await _dbSet
            .AddRangeAsync(jobs);
    }

    public async Task<List<ImageDeletionJob>>
        GetPendingJobsAsync(int batchSize)
    {
        return await _dbSet
            .OrderBy(x => x.CreatedAt)
            .Take(batchSize)
            .ToListAsync();
    }
}