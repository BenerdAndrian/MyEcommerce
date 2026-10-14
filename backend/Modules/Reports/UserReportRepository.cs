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
            // User chưa có report nào: trước đây reports[0] → 500 (session 7). Service điền lại user.
            UserName = reports.FirstOrDefault()?.User.UserName ?? string.Empty,
            AvatarUrl = reports.FirstOrDefault()?.User.AvatarUrl,
            UserReports = reports.Select(x=> new UserReportDto
            {
                ReportId = x.ReportId,
                // Lý do report là FK tuỳ chọn
                TargetId = x.Report.ReportReasonTemplate?.ReportTarget?.Id ?? 0,
                TargetName = x.Report.ReportReasonTemplate?.ReportTarget?.TargetName ?? string.Empty,
                ReportMessage = x.Report.ReportReasonTemplate?.Message ?? string.Empty,
                ReportTitle = x.Report.ReportReasonTemplate?.ReportTitle ?? string.Empty,
                Data = x.Data,
                Status = x.Report.ReportStatus
            }).ToList()
        };
    }
}