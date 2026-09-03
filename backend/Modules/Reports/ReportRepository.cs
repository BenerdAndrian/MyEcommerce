using CloudinaryDotNet;
using ef;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;
public class ReportRepository
    : BaseRepository<Report>,
      IReportRepository
{

    public ReportRepository(StoreDbContext context)
        : base(context)
    {

    }
    //quản lý các report của mình
   public async Task<PagedResult<ReportResponseDto>> QueryByUserIdAsync(
    int userId,
    QueryReportDto query)
{
    IQueryable<Report> reports = _dbSet
        .AsNoTracking()
        .Include(x => x.ReportReasonTemplate)
            .ThenInclude(x => x.ReportTarget)
        .Include(x => x.UserReports)
            .ThenInclude(x => x.User)
        .Where(x => x.UserReports.Any(x => x.UserId == userId));

    // FILTER
    reports = reports.ApplyFilter(
        query.Status.HasValue,
        x => x.ReportStatus == query.Status!.Value);

    reports = reports.ApplyFilter(
        query.ReportTargetId.HasValue,
        x => x.ReportReasonTemplate.ReportTargetId ==
             query.ReportTargetId!.Value);

    // SEARCH
    if (!string.IsNullOrWhiteSpace(query.Search))
    {
        var search = query.Search.Trim();

        reports = reports.ApplyFilter(
            true,
            x =>
                x.ReportReasonTemplate.ReportTitle.Contains(search) ||
                x.ReportReasonTemplate.Message.Contains(search));
    }

    // SORT
    var sortBy = query.SortBy?
        .Trim()
        .ToUpperInvariant();

    reports = reports.ApplySort(
        query.Descending,
        sortBy,
        new Dictionary<string, Expression<Func<Report, object>>>
        {
            ["CREATEDAT"] = x => x.CreatedAt,
            ["STATUS"] = x => x.ReportStatus,
            ["REPORTID"] = x => x.ReportId
        },x=>x.ReportId);

    // PROJECTION + PAGINATION
    return await reports
        .Select(x => new ReportResponseDto
        {
            ReportId = x.ReportId,
            TargetId = x.TargetId,
            TargetName = x.ReportReasonTemplate.ReportTarget.TargetName,
            ReportTitle = x.ReportReasonTemplate.ReportTitle,
            ReportMessage = x.ReportReasonTemplate.Message,

            UserId = x.UserReports
                .FirstOrDefault()
                .UserId,

            UserName = x.UserReports
                .FirstOrDefault()
                .User.UserName,

            Status = x.ReportStatus,

            Data = x.UserReports
                .FirstOrDefault()
                .Data,

            AvatarUrl = x.UserReports
                .FirstOrDefault()
                .User.AvatarUrl
        })
        .ToPagedResultAsync(
            query.Page,
            query.PageSize);
}

    //Quản lý các report của các user
    // Quản lý các report của các user
   public async Task<PagedResult<ReportResponseDto>> QueryAsync(
    QueryReportDto query)
{
    IQueryable<Report> reports = _dbSet
        .AsNoTracking()
        .Include(x => x.ReportReasonTemplate)
            .ThenInclude(x => x.ReportTarget)
        .Include(x => x.UserReports)
            .ThenInclude(x => x.User);

    // FILTER
    reports = reports.ApplyFilter(
        query.Status.HasValue,
        x => x.ReportStatus == query.Status!.Value);

    reports = reports.ApplyFilter(
        query.ReportTargetId.HasValue,
        x =>
            x.ReportReasonTemplate != null &&
            x.ReportReasonTemplate.ReportTargetId ==
            query.ReportTargetId!.Value);

    reports = reports.ApplyFilter(
        query.ReportReasonTemplateId.HasValue,
        x => x.ReportReasonTemplateId ==
             query.ReportReasonTemplateId!.Value);

    // SEARCH
    if (!string.IsNullOrWhiteSpace(query.Search))
    {
        var search = query.Search.Trim();

        reports = reports.ApplyFilter(
            true,
            x =>
                (x.ReportReasonTemplate != null &&
                (
                    x.ReportReasonTemplate.ReportTitle.Contains(search) ||
                    x.ReportReasonTemplate.Message.Contains(search)
                ))
                ||
                x.UserReports.Any(ur =>
                    ur.User.UserName.Contains(search)));
    }

    // SORT
    var sortBy = query.SortBy?
        .Trim()
        .ToUpperInvariant();

    reports = reports.ApplySort(
        query.Descending,
        sortBy,
        new Dictionary<
            string,
            System.Linq.Expressions.Expression<Func<Report, object>>>
        {
            ["CREATEDAT"] = x => x.CreatedAt,
            ["STATUS"] = x => x.ReportStatus,
            ["REPORTID"] = x => x.ReportId
        },
        x => x.ReportId);

    // PROJECTION + PAGINATION
    return await reports
        .Select(x => new ReportResponseDto
        {
            ReportId = x.ReportId,
            TargetId = x.TargetId,
            TargetName = x.ReportReasonTemplate.ReportTarget.TargetName,
            ReportTitle = x.ReportReasonTemplate.ReportTitle,
            ReportMessage = x.ReportReasonTemplate.Message,

            UserId = x.UserReports
                .FirstOrDefault()
                .UserId,

            UserName = x.UserReports
                .FirstOrDefault()
                .User.UserName,

            Status = x.ReportStatus,

            Data = x.UserReports
                .FirstOrDefault()
                .Data,

            AvatarUrl = x.UserReports
                .FirstOrDefault()
                .User.AvatarUrl
        })
        .ToPagedResultAsync(
            query.Page,
            query.PageSize);
}
}