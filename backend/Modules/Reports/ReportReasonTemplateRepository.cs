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

    public Task<List<ReportReasonTemplateResponseDto>>
        GetByTargetIdAsync(int targetId) =>
        QueryAsync(targetId, activeOnly: true);

    public async Task<List<ReportReasonTemplateResponseDto>> QueryAsync(int? targetId, bool activeOnly) =>
        await Project(_dbSet.AsNoTracking()
                .Where(x => targetId == null || x.ReportTargetId == targetId)
                .Where(x => !activeOnly || x.IsActive)
                .OrderBy(x => x.ReportTargetId)
                .ThenBy(x => x.SortOrder)
                .ThenBy(x => x.Id))
            .ToListAsync();

    public async Task<ReportReasonTemplateResponseDto?> GetDtoAsync(int id) =>
        await Project(_dbSet.AsNoTracking().Where(x => x.Id == id)).FirstOrDefaultAsync();

    // ReportTitle là nvarchar(max) (không đánh index được): kiểm trùng ở service, đủ cho danh mục Admin
    public async Task<bool> TitleExistsAsync(int targetId, string title, int? exceptId) =>
        await _dbSet.AnyAsync(x => x.ReportTargetId == targetId && x.ReportTitle == title && x.Id != exceptId);

    public async Task<bool> IsUsedAsync(int id) =>
        await _context.Set<UserReport>().AnyAsync(x => x.ReportReasonTemplateId == id) ||
        await _context.Set<Report>().AnyAsync(x => x.ReportReasonTemplateId == id);

    // Một chỗ map entity → DTO
    private static IQueryable<ReportReasonTemplateResponseDto> Project(IQueryable<ReportReasonTemplate> query) =>
        query.Select(x => new ReportReasonTemplateResponseDto
        {
            ReportReasonTemplateId = x.Id,
            ReportTargetId = x.ReportTargetId,
            ReportTargetName = x.ReportTarget.TargetName,
            ReportTitle = x.ReportTitle,
            Message = x.Message,
            IsActive = x.IsActive,
            SortOrder = x.SortOrder
        });
}
