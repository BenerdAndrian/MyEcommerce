using CloudinaryDotNet;
using ef;
using Microsoft.EntityFrameworkCore;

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
        IQueryable<Report> reports = _dbSet.AsNoTracking().Include(x=>x.ReportReasonTemplate)
                                  .ThenInclude(x=>x.ReportTarget)
                                  .Include(x=>x.UserReports)
                                  .ThenInclude(x=>x.User)
                                  .Where(x=>x.UserReports.Any(x=>x.UserId == userId));
        if (query.Status.HasValue)
        {
            reports = reports.Where(x=>x.ReportStatus == query.Status.Value);
        }

        if (query.ReportTargetId.HasValue)
        {
            reports = reports.Where(x=>x.ReportReasonTemplate.ReportTargetId == query.ReportTargetId.Value);
        }
        
        if(!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            reports = reports.Where(x=>
            x.ReportReasonTemplate.ReportTitle.Contains(search)
            ||
            x.ReportReasonTemplate.Message.Contains(search)
            );
        }
       reports = query.SortBy switch
       {
           "CreatedAt"=> query.Descending?
           reports.OrderByDescending(x=>x.CreatedAt)
           : reports.OrderBy(x=>x.CreatedAt),
           "Status"=> query.Descending?
           reports.OrderByDescending(x=>x.ReportStatus)
           :reports.OrderBy(x=>x.ReportStatus),
           _=>reports.OrderByDescending(x=>x.ReportId)
       };
       var totalItems = await reports.CountAsync();

       var items = await reports.Skip((query.Page - 1) * query.PageSize)
       .Take(query.PageSize)
       .Select(x=> new ReportResponseDto
       {
             ReportId = x.ReportId,
                TargetId = x.TargetId,
                TargetName = x.ReportReasonTemplate.ReportTarget.TargetName,
                ReportTitle = x.ReportReasonTemplate.ReportTitle,
                ReportMessage = x.ReportReasonTemplate.Message,
                UserId = x.UserReports.FirstOrDefault(y=>x.ReportId == y.ReportId).UserId,
                UserName = x.UserReports.FirstOrDefault(y=>x.ReportId == y.ReportId).User.UserName,
                Status = x.ReportStatus,
                Data = x.UserReports.FirstOrDefault(y=>x.ReportId == y.ReportId).Data,
                AvatarUrl = x.UserReports.FirstOrDefault(y=>x.ReportId == y.ReportId).User.AvatarUrl
       }).ToListAsync();
      
      return new PagedResult<ReportResponseDto>
      {
          Items = items,
          TotalItems = totalItems,
          PageSize = query.PageSize,
          CurrentPage = query.Page,
          TotalPages = (int)Math.Ceiling((double)totalItems/query.PageSize)
      };
    }
    
    //Quản lý các report của các user
    public async Task<PagedResult<ReportResponseDto>>
        QueryAsync(QueryReportDto query)

    {
        IQueryable<Report> reports = _dbSet
            .AsNoTracking()
            .Include(x => x.ReportReasonTemplate)
                .ThenInclude(x => x.ReportTarget)
            .Include(x=>x.UserReports)
                .ThenInclude(x=>x.User);

        // FILTER
        if (query.Status.HasValue)
        {
            reports = reports.Where(x =>
                x.ReportStatus == query.Status.Value);
        }

        if (query.ReportTargetId.HasValue)
        {
            reports = reports.Where(x =>
                x.ReportReasonTemplate != null &&
                x.ReportReasonTemplate.ReportTargetId ==
                query.ReportTargetId.Value);
        }

        if (query.ReportReasonTemplateId.HasValue)
        {
            reports = reports.Where(x =>
                x.ReportReasonTemplateId ==
                query.ReportReasonTemplateId.Value);
        }

        // SEARCH
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();

            reports = reports.Where(x =>
                x.ReportReasonTemplate != null &&
                (
                    x.ReportReasonTemplate.ReportTitle
                        .Contains(search)
                    ||
                    x.ReportReasonTemplate.Message
                        .Contains(search)
                    
                )
                ||
                x.UserReports.Any(x=>x.User.UserName.Contains(search))
                );
        }

        // SORT
        reports = query.SortBy switch
        {
            "CreatedAt" => query.Descending
                ? reports.OrderByDescending(x => x.CreatedAt)
                : reports.OrderBy(x => x.CreatedAt),

            "Status" => query.Descending
                ? reports.OrderByDescending(x => x.ReportStatus)
                : reports.OrderBy(x => x.ReportStatus),

            _ => reports.OrderByDescending(x => x.ReportId)
        };

        // COUNT
        var totalItems =
            await reports.CountAsync();

        // PAGINATION + PROJECTION
        var items = await reports
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(x => new ReportResponseDto
            {
                ReportId = x.ReportId,
                TargetId = x.TargetId,
                TargetName = x.ReportReasonTemplate.ReportTarget.TargetName,
                ReportTitle = x.ReportReasonTemplate.ReportTitle,
                ReportMessage = x.ReportReasonTemplate.Message,
                UserId = x.UserReports.FirstOrDefault(y=>x.ReportId == y.ReportId).UserId,
                UserName = x.UserReports.FirstOrDefault(y=>x.ReportId == y.ReportId).User.UserName,
                Status = x.ReportStatus,
                Data = x.UserReports.FirstOrDefault(y=>x.ReportId == y.ReportId).Data,
                AvatarUrl = x.UserReports.FirstOrDefault(y=>x.ReportId == y.ReportId).User.AvatarUrl
            })
            .ToListAsync();

        return new PagedResult<ReportResponseDto>
        {
            Items = items,
            CurrentPage = query.Page,
            PageSize = query.PageSize,
            TotalItems = totalItems,
            TotalPages =
                (int)Math.Ceiling(
                    (double)totalItems /
                    query.PageSize)
        };
    }
}