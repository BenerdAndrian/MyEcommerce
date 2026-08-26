public interface IReportReasonTemplateRepository
    : IBaseRepository<ReportReasonTemplate>
{
    Task<List<ReportReasonTemplateResponseDto>>
        GetByTargetIdAsync(int targetId);
}