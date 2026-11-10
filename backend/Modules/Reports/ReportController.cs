using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/reports")]
public class ReportController : ControllerBase
{
    private readonly IReportService _reportService;

    public ReportController(IReportService reportService)
    {
        _reportService = reportService;
    }

    // GET api/reports
    // Admin: Xem tất cả report
    [Authorize(Roles = "Admin")]
    [HttpGet]
    [ProducesResponseType<PagedResult<ReportResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetReports([FromQuery] QueryReportDto dto)
    {
        var reports = await _reportService.QueryReportAsync(dto);

        return Ok(reports);
    }

    // GET api/reports/{reportId}
    // Admin: Xem chi tiết một report
    [Authorize(Roles = "Admin")]
    [HttpGet("{reportId:int}")]
    [ProducesResponseType<ReportResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetReportById(int reportId)
    {
        var report = await _reportService.GetByIdAsync(reportId);

        return Ok(report);
    }

    // GET api/reports/me
    // User: Xem các report mình đã gửi
    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType<PagedResult<ReportResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMyReports([FromQuery] QueryReportDto dto)
    {
        var reports = await _reportService.GetMyReportsAsync(dto);

        return Ok(reports);
    }

    // GET api/users/{userId}/reports
    // Admin: Xem các report của một user
    [Authorize(Roles = "Admin")]
    [HttpGet("~/api/users/{userId:int}/reports")]
    [ProducesResponseType<UserReportResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUserReports(int userId)
    {
        var reports = await _reportService.GetReportsByUserIdAsync(userId);

        return Ok(reports);
    }

    // GET api/report-reason-templates?targetId=1
    // User: Lấy các lý do report của một loại đối tượng
    [Authorize]
    [HttpGet("~/api/report-reason-templates")]
    [ProducesResponseType<List<ReportReasonTemplateResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetReportReasonTemplates(
        [FromQuery] int targetId)
    {
        var reasons =
            await _reportService.GetReasonTemplatesAsync(targetId);

        return Ok(reasons);
    }

    // POST api/reports
    // User: Tạo report
    [Authorize]
    [HttpPost]
    [ProducesResponseType<CreatedReportDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateReport(
        [FromBody] CreateReportDto request)
    {
        var reportId = await _reportService.CreateAsync(request);

        return CreatedAtAction(
            nameof(GetReportById),
            new { reportId },
            new CreatedReportDto(reportId));
    }

    // POST api/reports/{reportId}/accept: Admin chấp nhận (bình luận bị báo cáo tự ẩn); body { "note": "..." }
    [Authorize(Roles = "Admin")]
    [HttpPost("{reportId:int}/accept")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Accept(int reportId, [FromBody] ResolveReportDto? request)
    {
        await _reportService.AcceptAsync(reportId, request?.Note);
        return NoContent();
    }

    // POST api/reports/{reportId}/reject: Admin từ chối; body { "note": "..." }
    [Authorize(Roles = "Admin")]
    [HttpPost("{reportId:int}/reject")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Reject(int reportId, [FromBody] ResolveReportDto? request)
    {
        await _reportService.RejectAsync(reportId, request?.Note);
        return NoContent();
    }

    // DELETE api/reports/{reportId}/me
    // User: Rút report của chính mình
    [Authorize]
    [HttpDelete("{reportId:int}/me")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteMyReport(int reportId)
    {
        await _reportService.DeleteMyReportAsync(reportId);

        return NoContent();
    }

}

// Mã báo cáo vi phạm vừa tạo
public sealed record CreatedReportDto(int ReportId);
