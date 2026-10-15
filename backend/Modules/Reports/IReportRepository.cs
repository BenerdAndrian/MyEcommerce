public interface IReportRepository : IBaseRepository<Report>
{
    Task<PagedResult<ReportResponseDto>> QueryAsync(QueryReportDto query, int? reporterUserId = null);

    Task<ReportResponseDto?> GetReportDetailAsync(int reportId);

    // Report đang chờ xử lý của đối tượng (mỗi đối tượng tối đa một)
    Task<Report?> GetOpenReportAsync(ReportTargetType targetType, int targetId);
}
