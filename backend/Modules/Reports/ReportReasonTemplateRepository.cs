using Microsoft.EntityFrameworkCore;
using ef;

public class ReportReasonTemplateRepository
    : BaseRepository<ReportReasonTemplate>,
      IReportReasonTemplateRepository
{
    private readonly StoreDbContext _context;

    public ReportReasonTemplateRepository(
        StoreDbContext context)
        : base(context)
    {
        _context = context;
    }

    public async Task<List<ReportReasonTemplateResponseDto>>
        GetByTargetIdAsync(int targetId)
    {
        return await _dbSet
            .AsNoTracking()
            .Where(x => x.ReportTargetId == targetId)
            .Select(x => new ReportReasonTemplateResponseDto
            {
                ReportReasonTemplateId =
                    x.Id,

                ReportTitle = x.ReportTitle,

                Message = x.Message
            })
            .ToListAsync();
    }
}