
public class ReportService : IReportService
{
    private readonly IReportRepository _reportRepository;
    private readonly IUserRepository _userRepository;
    private readonly IUserReportRepository _userReportRepository;
    private readonly IReportReasonTemplateRepository
        _reportReasonTemplateRepository;

    private readonly ICurrentUserService _currentUserService;
    private readonly IUnitOfWork _unitOfWork;

    public ReportService(
        IReportRepository reportRepository,
        IUserRepository userRepository,
        IUserReportRepository userReportRepository,
        IReportReasonTemplateRepository reportReasonTemplateRepository,
        ICurrentUserService currentUserService,
        IUnitOfWork unitOfWork)
    {
        _reportRepository = reportRepository;
        _userRepository = userRepository;
        _userReportRepository = userReportRepository;
        _reportReasonTemplateRepository =
            reportReasonTemplateRepository;
        _currentUserService = currentUserService;
        _unitOfWork = unitOfWork;
    }

    //hàm chuẩn hóa dữ liệu sau khi đã validate ở tầng DTO
    private QueryReportDto NormalizeQuery(QueryReportDto query)
    {
        query.Page = Math.Max(query.Page, 1);
        //clamp laf hafm giu pageSize luon nam tronng khoan 1-100
        query.PageSize =
            Math.Clamp(query.PageSize, 1, 100);

        query.Search = string.IsNullOrWhiteSpace(query.Search)
            ? null
            : query.Search.Trim();

        return query;
    }
    //hàm validate tầng service(attr ko thể validate này.)
    private static readonly HashSet<string> AllowedSortFields =
       new(StringComparer.OrdinalIgnoreCase)
       {
           "CreatedAt",
           "Status",
           "ReportId"
       };

    public async Task<PagedResult<ReportResponseDto>>
        QueryReportAsync(QueryReportDto query)
    {
        NormalizeQuery(query);
        if (!string.IsNullOrWhiteSpace(query.SortBy) &&
            !AllowedSortFields.Contains(query.SortBy))
        {
            throw new BadRequestException("SortBy không hợp lệ");
        }

        return await _reportRepository.QueryAsync(query);

    }

    public async Task<ReportResponseDto> GetByIdAsync(int reportId)
    {
        var report = await _reportRepository.GetReportDetailAsync(reportId);
        if (report == null) throw new NotFoundException("Không tìm thấy report.");
        return report;
    }

    public async Task<PagedResult<ReportResponseDto>>
        GetMyReportsAsync(QueryReportDto query)
    {
        var userId = _currentUserService.UserId;

        query = NormalizeQuery(query);

        return await _reportRepository
            .QueryByUserIdAsync(userId, query);
    }

    public async Task<UserReportResponseDto>
        GetReportsByUserIdAsync(int userId)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if(user == null) throw new NotFoundException("khong tim thay user");
        var result = await _userReportRepository
            .GetReportsByUserIdAsync(userId);
        result.UserName = user.UserName;
        result.AvatarUrl = user.AvatarUrl;
        return result;
    }

    public async Task<List<ReportReasonTemplateResponseDto>>
        GetReasonTemplatesAsync(int targetId)
    {
        return await _reportReasonTemplateRepository
            .GetByTargetIdAsync(targetId);
    }

    public async Task<int> CreateAsync(CreateReportDto request)
    {
        var userId = _currentUserService.UserId;

        // Validate reason template nếu user chọn
        if (request.ReportReasonTemplateId.HasValue)
        {
            var template =
                await _reportReasonTemplateRepository
                    .GetByIdAsync(
                        request.ReportReasonTemplateId.Value);

            if (template == null)
                throw new NotFoundException(
                    "Không tìm thấy lý do report.");

           
        }

        // Business validation...
        // Ví dụ: user đã report target này chưa?

        var report = new Report
        {
            ReportReasonTemplateId =
                request.ReportReasonTemplateId,

            TargetId = request.TargetId,

            ReportStatus = ReportStatus.Pending
        };

        await _reportRepository.AddAsync(report);

        var userReport = new UserReport
        {
            UserId = userId,
            Report = report,
            Data = request.Data,
        };

        await _userReportRepository.AddAsync(userReport);

        await _unitOfWork.SaveChangesAsync();

        return report.Id;
    }

    public async Task UpdateStatusAsync(
        int reportId,
        ReportStatus status)
    {
        var report =
            await _reportRepository.GetByIdAsync(reportId);

        if (report == null)
            throw new NotFoundException(
                "Không tìm thấy report.");

        // Business rule chuyển trạng thái đặt ở đây.

        report.ReportStatus = status;

        await _unitOfWork.SaveChangesAsync();
    }

    public async Task DeleteMyReportAsync(int reportId)
    {
        var userId = _currentUserService.UserId;

        var userReport =
            await _userReportRepository
                .GetByReportIdAndUserIdAsync(
                    reportId,
                    userId);

        if (userReport == null)
            throw new NotFoundException(
                "Không tìm thấy report của bạn.");

        await _userReportRepository
            .DeleteByIdAsync(userReport.Id);

        await _unitOfWork.SaveChangesAsync();
    }


}