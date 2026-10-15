using ef;
using Microsoft.EntityFrameworkCore;

public class UserReportRepository
    : BaseRepository<UserReport>,
      IUserReportRepository
{
    public UserReportRepository(StoreDbContext context)
        : base(context)
    {
    }

    public Task<UserReport?> GetByReportIdAndUserIdAsync(int reportId, int userId) =>
        _dbSet.FirstOrDefaultAsync(x => x.ReportId == reportId && x.UserId == userId);

    public Task<List<int>> GetReporterIdsAsync(int reportId) =>
        _dbSet.Where(x => x.ReportId == reportId).Select(x => x.UserId).ToListAsync();
}
