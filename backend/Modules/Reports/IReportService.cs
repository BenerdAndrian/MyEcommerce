public interface IReportService
{
    Task<PagedResult<ReportResponseDto>> QueryReportAsync(
        QueryReportDto query);


    Task<ReportResponseDto> GetByIdAsync(int reportId);

    Task<PagedResult<ReportResponseDto>> GetMyReportsAsync(
        QueryReportDto query);

    Task<UserReportResponseDto>
        GetReportsByUserIdAsync(int userId);

    Task<List<ReportReasonTemplateResponseDto>>
        GetReasonTemplatesAsync(int targetId);

    Task<int> CreateAsync(CreateReportDto request);

    Task UpdateStatusAsync(
        int reportId,
        ReportStatus status);

    Task DeleteMyReportAsync(int reportId);
}