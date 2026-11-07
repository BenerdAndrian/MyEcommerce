// Report (user s13): khách báo cáo bình luận/sản phẩm, shop (Admin) báo cáo bình luận; Admin chấp nhận/từ chối.
// Mỗi đối tượng có tối đa một report đang chờ, mỗi người báo cáo một lần; quy tắc theo loại đối tượng nằm ở
// IReportTargetHandler; thông báo qua sự kiện ReportFiled / ReportResolved (Modules/Notification/Rules).
public class ReportService : IReportService
{
    private static readonly HashSet<string> AllowedSortFields =
        new(StringComparer.OrdinalIgnoreCase) { "CreatedAt", "Status", "ReportId", "ReporterCount" };

    private readonly IReportRepository _reportRepository;
    private readonly IUserRepository _userRepository;
    private readonly IUserReportRepository _userReportRepository;
    private readonly IReportReasonTemplateRepository _reportReasonTemplateRepository;
    private readonly IEnumerable<IReportTargetHandler> _targetHandlers;
    private readonly IDomainEventOutbox _domainEvents;
    private readonly ICurrentUserService _currentUserService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;
    private readonly IUserNameLookup _userNames;

    public ReportService(
        IReportRepository reportRepository,
        IUserRepository userRepository,
        IUserReportRepository userReportRepository,
        IReportReasonTemplateRepository reportReasonTemplateRepository,
        IEnumerable<IReportTargetHandler> targetHandlers,
        IDomainEventOutbox domainEvents,
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider,
        IUserNameLookup userNames)
    {
        _userNames = userNames;
        _reportRepository = reportRepository;
        _userRepository = userRepository;
        _userReportRepository = userReportRepository;
        _reportReasonTemplateRepository = reportReasonTemplateRepository;
        _targetHandlers = targetHandlers;
        _domainEvents = domainEvents;
        _currentUserService = currentUserService;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    private DateTime Now => _timeProvider.GetUtcNow().UtcDateTime;

    private static QueryReportDto Normalize(QueryReportDto query)
    {
        query.Page = Math.Max(query.Page, 1);
        query.PageSize = Math.Clamp(query.PageSize, 1, 100);
        query.Search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();

        if (!string.IsNullOrWhiteSpace(query.SortBy) && !AllowedSortFields.Contains(query.SortBy))
            throw new BadRequestException("SortBy không hợp lệ");

        return query;
    }

    private IReportTargetHandler HandlerFor(ReportTargetType type) =>
        _targetHandlers.FirstOrDefault(x => x.Type == type)
        ?? throw new BadRequestException("Loại đối tượng báo cáo không được hỗ trợ.");

    public async Task<PagedResult<ReportResponseDto>> QueryReportAsync(QueryReportDto query)
    {
        var page = await _reportRepository.QueryAsync(Normalize(query));
        await FillResolverNamesAsync(page.Items);
        return page;
    }

    public async Task<ReportResponseDto> GetByIdAsync(int reportId)
    {
        var report = await _reportRepository.GetReportDetailAsync(reportId)
            ?? throw new NotFoundException("Không tìm thấy report.");
        await FillResolverNamesAsync([report]);
        return report;
    }

    // Màn hình admin: tên nhân viên xử lý thay vì "#id" (một truy vấn cho cả trang). Khách (GetMyReports) không nhận tên nhân viên.
    private async Task FillResolverNamesAsync(IReadOnlyCollection<ReportResponseDto> reports)
    {
        var names = await _userNames.GetNamesAsync(reports.Select(x => x.ResolvedByUserId));
        foreach (var report in reports)
            report.ResolvedByUserName = names.NameOf(report.ResolvedByUserId);
    }

    public Task<PagedResult<ReportResponseDto>> GetMyReportsAsync(QueryReportDto query) =>
        _reportRepository.QueryAsync(Normalize(query), _currentUserService.UserId);

    public async Task<UserReportResponseDto> GetReportsByUserIdAsync(int userId)
    {
        var user = await _userRepository.GetByIdAsync(userId)
            ?? throw new NotFoundException("khong tim thay user");

        var reports = await _reportRepository.QueryAsync(new QueryReportDto { PageSize = 100 }, userId);
        await FillResolverNamesAsync(reports.Items);

        return new UserReportResponseDto
        {
            UserId = userId,
            UserName = user.UserName,
            AvatarUrl = user.AvatarUrl,
            Reports = reports.Items
        };
    }

    public Task<List<ReportReasonTemplateResponseDto>> GetReasonTemplatesAsync(int targetId) =>
        _reportReasonTemplateRepository.GetByTargetIdAsync(targetId);

    public async Task<int> CreateAsync(CreateReportDto request)
    {
        var userId = _currentUserService.UserId;
        var handler = HandlerFor(request.TargetType);

        await handler.EnsureReportableAsync(request.TargetId, _currentUserService, default);

        if (request.ReportReasonTemplateId.HasValue)
        {
            var template = await _reportReasonTemplateRepository.GetByIdAsync(request.ReportReasonTemplateId.Value)
                ?? throw new NotFoundException("Không tìm thấy lý do report.");

            if (template.ReportTargetId != (int)request.TargetType)
                throw new BadRequestException("Lý do không áp dụng cho loại đối tượng này.");

            // s15k: Admin đã tắt lý do này
            if (!template.IsActive)
                throw new BadRequestException("Lý do này không còn được sử dụng, hãy chọn lý do khác.");
        }
        else if (string.IsNullOrWhiteSpace(request.Data))
        {
            throw new BadRequestException("Hãy chọn lý do hoặc mô tả lý do báo cáo.");
        }

        var report = await _reportRepository.GetOpenReportAsync(request.TargetType, request.TargetId);
        var isNew = report == null;

        if (report == null)
        {
            report = new Report
            {
                TargetType = request.TargetType,
                TargetId = request.TargetId,
                ReportStatus = ReportStatus.Pending,
                CreatedAt = Now
            };
            await _reportRepository.AddAsync(report);
            await _unitOfWork.SaveChangesAsync();
        }
        else if (await _userReportRepository.GetByReportIdAndUserIdAsync(report.Id, userId) != null)
        {
            throw new ConflictException("Bạn đã báo cáo đối tượng này và đang chờ xử lý.");
        }

        await _userReportRepository.AddAsync(new UserReport
        {
            UserId = userId,
            ReportId = report.Id,
            ReportReasonTemplateId = request.ReportReasonTemplateId,
            Data = string.IsNullOrWhiteSpace(request.Data) ? null : request.Data.Trim(),
            CreatedAt = Now
        });

        _domainEvents.Add(new ReportFiled(report.Id, report.TargetType, report.TargetId, userId, isNew));
        await _unitOfWork.SaveChangesAsync();

        return report.Id;
    }

    public Task AcceptAsync(int reportId, string? note) => ResolveAsync(reportId, accepted: true, note);

    public Task RejectAsync(int reportId, string? note) => ResolveAsync(reportId, accepted: false, note);

    private async Task ResolveAsync(int reportId, bool accepted, string? note)
    {
        var report = await _reportRepository.GetByIdAsync(reportId)
            ?? throw new NotFoundException("Không tìm thấy report.");

        if (report.ReportStatus is not (ReportStatus.Pending or ReportStatus.Processing or ReportStatus.Confirmed))
            throw new BadRequestException("Report đã được xử lý.");

        var handler = HandlerFor(report.TargetType);

        report.ReportStatus = accepted ? ReportStatus.Accepted : ReportStatus.Rejected;
        report.ResolvedAt = Now;
        report.ResolvedByUserId = _currentUserService.UserId;
        report.ResolutionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();

        int? affectedUserId = null;
        if (accepted)
        {
            await handler.OnAcceptedAsync(report.TargetId, default);
            affectedUserId = await handler.AffectedUserIdAsync(report.TargetId, default);
        }

        _domainEvents.Add(new ReportResolved(report.Id, report.TargetType, report.TargetId, accepted, affectedUserId));
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task DeleteMyReportAsync(int reportId)
    {
        var userReport = await _userReportRepository.GetByReportIdAndUserIdAsync(reportId, _currentUserService.UserId)
            ?? throw new NotFoundException("Không tìm thấy report của bạn.");

        var report = await _reportRepository.GetByIdAsync(reportId);
        if (report != null && report.ReportStatus != ReportStatus.Pending)
            throw new BadRequestException("Report đã được xử lý, không thể rút.");

        await _userReportRepository.DeleteByIdAsync(userReport.Id);

        // Không còn ai khác báo cáo → bỏ report đang chờ
        if (report != null && (await _userReportRepository.GetReporterIdsAsync(reportId)).All(x => x == userReport.UserId))
            await _reportRepository.DeleteByIdAsync(reportId);

        await _unitOfWork.SaveChangesAsync();
    }
}
