public interface IUserReportRepository
    : IBaseRepository<UserReport>
{
    Task<UserReport?>
        GetByReportIdAndUserIdAsync(
            int reportId,
            int userId);

    Task<UserReportResponseDto> GetReportsByUserIdAsync(int userId);
}