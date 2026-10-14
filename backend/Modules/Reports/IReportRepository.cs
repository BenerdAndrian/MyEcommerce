public interface IReportRepository : IBaseRepository<Report>
{
    Task<PagedResult<ReportResponseDto>> QueryAsync(
        QueryReportDto query);

    Task<PagedResult<ReportResponseDto>> QueryByUserIdAsync(
        int userId,
        QueryReportDto query);

    Task<ReportResponseDto?> GetReportDetailAsync(int reportId);
}