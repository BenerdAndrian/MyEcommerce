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
    public async Task<IActionResult> GetReports([FromQuery] QueryReportDto dto)
    {
        var reports = await _reportService.QueryReportAsync(dto);

        return Ok(reports);
    }

    // GET api/reports/{reportId}
    // Admin: Xem chi tiết một report
    [Authorize(Roles = "Admin")]
    [HttpGet("{reportId:int}")]
    public async Task<IActionResult> GetReportById(int reportId)
    {
        var report = await _reportService.GetByIdAsync(reportId);

        return Ok(report);
    }

    // GET api/reports/me
    // User: Xem các report mình đã gửi
    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> GetMyReports([FromQuery] QueryReportDto dto)
    {
        var reports = await _reportService.GetMyReportsAsync(dto);

        return Ok(reports);
    }

    // GET api/users/{userId}/reports
    // Admin: Xem các report của một user
    [Authorize(Roles = "Admin")]
    [HttpGet("~/api/users/{userId:int}/reports")]
    public async Task<IActionResult> GetUserReports(int userId)
    {
        var reports = await _reportService.GetReportsByUserIdAsync(userId);

        return Ok(reports);
    }

    // GET api/report-reason-templates?targetId=1
    // User: Lấy các lý do report của một loại đối tượng
    [Authorize]
    [HttpGet("~/api/report-reason-templates")]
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
    public async Task<IActionResult> CreateReport(
        [FromBody] CreateReportDto request)
    {
        var reportId = await _reportService.CreateAsync(request);

        return CreatedAtAction(
            nameof(GetReportById),
            new { reportId },
            new { reportId });
    }

    // PATCH api/reports/{reportId}/status
    // Admin: Thay đổi trạng thái report
    [Authorize(Roles = "Admin")]
    [HttpPatch("{reportId:int}/status")]
    public async Task<IActionResult> UpdateStatus(
        int reportId,
        [FromBody] UpdateReportStatusDto request)
    {
        await _reportService.UpdateStatusAsync(
            reportId,
            request.Status);

        return NoContent();
    }

    // DELETE api/reports/{reportId}/me
    // User: Rút report của chính mình
    [Authorize]
    [HttpDelete("{reportId:int}/me")]
    public async Task<IActionResult> DeleteMyReport(int reportId)
    {
        await _reportService.DeleteMyReportAsync(reportId);

        return NoContent();
    }

}