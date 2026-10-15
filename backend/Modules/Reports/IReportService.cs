public interface IReportService
{
    Task<PagedResult<ReportResponseDto>> QueryReportAsync(QueryReportDto query);

    Task<ReportResponseDto> GetByIdAsync(int reportId);

    Task<PagedResult<ReportResponseDto>> GetMyReportsAsync(QueryReportDto query);

    Task<UserReportResponseDto> GetReportsByUserIdAsync(int userId);

    Task<List<ReportReasonTemplateResponseDto>> GetReasonTemplatesAsync(int targetId);

    // Trả về id report (đang chờ) của đối tượng
    Task<int> CreateAsync(CreateReportDto request);

    Task AcceptAsync(int reportId, string? note);

    Task RejectAsync(int reportId, string? note);

    Task DeleteMyReportAsync(int reportId);
}
