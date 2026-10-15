using ef;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

public class ReportRepository
    : BaseRepository<Report>,
      IReportRepository
{
    private static readonly Dictionary<string, Expression<Func<Report, object>>> SortFields =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["CreatedAt"] = x => x.CreatedAt,
            ["Status"] = x => x.ReportStatus,
            ["ReportId"] = x => x.Id,
            ["ReporterCount"] = x => x.UserReports.Count
        };

    public ReportRepository(StoreDbContext context)
        : base(context)
    {
    }

    private static readonly Expression<Func<Report, ReportResponseDto>> ToResponseDto =
        x => new ReportResponseDto
        {
            ReportId = x.Id,
            TargetType = x.TargetType,
            TargetId = x.TargetId,
            Status = x.ReportStatus,
            CreatedAt = x.CreatedAt,
            ReporterCount = x.UserReports.Count,
            Reporters = x.UserReports
                .OrderBy(u => u.CreatedAt)
                .Select(u => new ReporterDto
                {
                    UserId = u.UserId,
                    UserName = u.User.UserName,
                    AvatarUrl = u.User.AvatarUrl,
                    ReportReasonTemplateId = u.ReportReasonTemplateId,
                    ReasonTitle = u.ReportReasonTemplate != null ? u.ReportReasonTemplate.ReportTitle : null,
                    Note = u.Data,
                    CreatedAt = u.CreatedAt
                })
                .ToList(),
            ResolvedAt = x.ResolvedAt,
            ResolvedByUserId = x.ResolvedByUserId,
            ResolutionNote = x.ResolutionNote
        };

    // Admin: mọi report; reporterUserId: chỉ report người đó đã gửi (và chỉ phần của người đó)
    public async Task<PagedResult<ReportResponseDto>> QueryAsync(QueryReportDto query, int? reporterUserId = null)
    {
        IQueryable<Report> reports = _dbSet.AsNoTracking();

        reports = reports
            .ApplyFilter(reporterUserId.HasValue, x => x.UserReports.Any(u => u.UserId == reporterUserId))
            .ApplyFilter(query.Status.HasValue, x => x.ReportStatus == query.Status!.Value)
            .ApplyFilter(query.ReportTargetId.HasValue, x => (int)x.TargetType == query.ReportTargetId!.Value)
            .ApplyFilter(query.ReportReasonTemplateId.HasValue,
                x => x.UserReports.Any(u => u.ReportReasonTemplateId == query.ReportReasonTemplateId))
            .ApplyFilter(!string.IsNullOrWhiteSpace(query.Search),
                x => x.UserReports.Any(u => u.Data != null && u.Data.Contains(query.Search!)));

        var page = await reports
            .ApplySort(query.Descending, query.SortBy, SortFields, x => x.CreatedAt)
            .Select(ToResponseDto)
            .ToPagedResultAsync(query.Page, query.PageSize);

        if (reporterUserId.HasValue)
        {
            foreach (var item in page.Items)
                item.Reporters = item.Reporters.Where(r => r.UserId == reporterUserId).ToList();
        }

        return page;
    }

    public Task<ReportResponseDto?> GetReportDetailAsync(int reportId) =>
        _dbSet.AsNoTracking().Where(x => x.Id == reportId).Select(ToResponseDto).FirstOrDefaultAsync();

    public Task<Report?> GetOpenReportAsync(ReportTargetType targetType, int targetId) =>
        _dbSet.FirstOrDefaultAsync(x =>
            x.TargetType == targetType && x.TargetId == targetId && x.ReportStatus == ReportStatus.Pending);
}
