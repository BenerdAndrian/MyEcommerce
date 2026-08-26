using ef;
using Microsoft.EntityFrameworkCore;

public class UserReportRepository
    : BaseRepository<UserReport>,
      IUserReportRepository
{

    public UserReportRepository(StoreDbContext context)
        : base(context)
    {
        
    }

    public async Task<UserReport?>
        GetByReportIdAndUserIdAsync(
            int reportId,
            int userId)
    {
        return await _dbSet
            .FirstOrDefaultAsync(x =>
                x.ReportId == reportId &&
                x.UserId == userId);
    }
    public async Task<UserReportResponseDto> GetReportsByUserIdAsync(int userId)
    {
        var reports = await _dbSet.Include(x=>x.User).Include(x=>x.Report).ThenInclude(x=>x.ReportReasonTemplate).ThenInclude(x=>x.ReportTarget).Where(x=>x.UserId == userId).ToListAsync();
        return new UserReportResponseDto
        {
            UserId = userId,
            UserName = reports[0].User.UserName,
            AvatarUrl = reports[0].User.AvatarUrl,
            UserReports = reports.Select(x=> new UserReportDto
            {
                ReportId = x.ReportId,
                TargetId = x.Report.ReportReasonTemplate.ReportTarget.ReportTargetId,
                TargetName = x.Report.ReportReasonTemplate.ReportTarget.TargetName,
                ReportMessage =x.Report.ReportReasonTemplate.Message,
                ReportTitle = x.Report.ReportReasonTemplate.ReportTitle,
                Data = x.Data,
                Status = x.Report.ReportStatus
            }).ToList()
        };
    }
}