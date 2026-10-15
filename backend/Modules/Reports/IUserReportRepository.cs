public interface IUserReportRepository
    : IBaseRepository<UserReport>
{
    Task<UserReport?> GetByReportIdAndUserIdAsync(int reportId, int userId);

    Task<List<int>> GetReporterIdsAsync(int reportId);
}
