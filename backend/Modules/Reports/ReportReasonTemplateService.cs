using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

// s15k (user duyệt 2026-10-22): Admin quản lý mẫu lý do báo cáo. Trước đó chỉ có API đọc → DB thật luôn rỗng,
// khách chỉ nhập lý do tự do. Mẫu đã được báo cáo dùng thì không xóa (lịch sử), chỉ tắt.
public interface IReportReasonTemplateService
{
    Task<List<ReportReasonTemplateResponseDto>> QueryAsync(int? targetId, bool activeOnly);
    Task<ReportReasonTemplateResponseDto> GetAsync(int id);
    Task<ReportReasonTemplateResponseDto> CreateAsync(SaveReportReasonTemplateDto dto);
    Task<ReportReasonTemplateResponseDto> UpdateAsync(int id, SaveReportReasonTemplateDto dto);
    Task SetActiveAsync(int id, bool active);
    Task DeleteAsync(int id);
}

public class ReportReasonTemplateService(
    IReportReasonTemplateRepository templates,
    IUnitOfWork unitOfWork) : IReportReasonTemplateService
{
    public Task<List<ReportReasonTemplateResponseDto>> QueryAsync(int? targetId, bool activeOnly) =>
        templates.QueryAsync(targetId, activeOnly);

    public async Task<ReportReasonTemplateResponseDto> GetAsync(int id) =>
        await templates.GetDtoAsync(id) ?? throw new NotFoundException("Không tìm thấy lý do báo cáo.");

    public async Task<ReportReasonTemplateResponseDto> CreateAsync(SaveReportReasonTemplateDto dto)
    {
        var (title, message) = await ValidateAsync(dto, null);
        var template = new ReportReasonTemplate
        {
            ReportTargetId = dto.ReportTargetId,
            ReportTitle = title,
            Message = message,
            SortOrder = dto.SortOrder,
            IsActive = dto.IsActive
        };
        await templates.AddAsync(template);
        await unitOfWork.SaveChangesAsync();
        return await GetAsync(template.Id);
    }

    // Sửa chữ (lỗi chính tả, làm rõ): báo cáo cũ trỏ cùng mẫu sẽ hiển thị chữ mới; đổi ý nghĩa thì tạo mẫu mới + tắt mẫu cũ
    public async Task<ReportReasonTemplateResponseDto> UpdateAsync(int id, SaveReportReasonTemplateDto dto)
    {
        var template = await templates.GetByIdAsync(id) ?? throw new NotFoundException("Không tìm thấy lý do báo cáo.");
        if (template.ReportTargetId != dto.ReportTargetId && await templates.IsUsedAsync(id))
            throw new BadRequestException("Lý do đã được dùng trong báo cáo, không đổi được loại đối tượng. Hãy tạo lý do mới.");

        var (title, message) = await ValidateAsync(dto, id);
        template.ReportTargetId = dto.ReportTargetId;
        template.ReportTitle = title;
        template.Message = message;
        template.SortOrder = dto.SortOrder;
        template.IsActive = dto.IsActive;
        await unitOfWork.SaveChangesAsync();
        return await GetAsync(id);
    }

    public async Task SetActiveAsync(int id, bool active)
    {
        var template = await templates.GetByIdAsync(id) ?? throw new NotFoundException("Không tìm thấy lý do báo cáo.");
        if (template.IsActive == active)
            throw new BadRequestException(active ? "Lý do này đang được dùng." : "Lý do này đã tắt.");
        template.IsActive = active;
        await unitOfWork.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id)
    {
        var template = await templates.GetByIdAsync(id) ?? throw new NotFoundException("Không tìm thấy lý do báo cáo.");
        if (await templates.IsUsedAsync(id))
            throw new ConflictException("Lý do đã được dùng trong báo cáo, không xóa được. Hãy tắt lý do này.");
        await templates.DeleteByIdAsync(template.Id);
        await unitOfWork.SaveChangesAsync();
    }

    private async Task<(string Title, string Message)> ValidateAsync(SaveReportReasonTemplateDto dto, int? exceptId)
    {
        if (!Enum.IsDefined(typeof(ReportTargetType), dto.ReportTargetId))
            throw new BadRequestException("Loại đối tượng báo cáo không hợp lệ.");

        var title = dto.ReportTitle?.Trim() ?? "";
        var message = dto.Message?.Trim() ?? "";
        if (title.Length == 0 || message.Length == 0)
            throw new BadRequestException("Lý do cần tiêu đề và nội dung.");
        if (dto.SortOrder < 0)
            throw new BadRequestException("Thứ tự không được âm.");
        if (await templates.TitleExistsAsync(dto.ReportTargetId, title, exceptId))
            throw new ConflictException("Đã có lý do cùng tiêu đề cho loại đối tượng này.");
        return (title, message);
    }
}

// api/admin/report-reason-templates (Admin). Khách đọc mẫu đang bật qua GET api/report-reason-templates?targetId=
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/admin/report-reason-templates")]
public class ReportReasonTemplateAdminController(IReportReasonTemplateService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<List<ReportReasonTemplateResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Query([FromQuery] int? targetId, [FromQuery] bool activeOnly = false) =>
        Ok(await service.QueryAsync(targetId, activeOnly));

    [HttpGet("{id:int}")]
    [ProducesResponseType<ReportReasonTemplateResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(int id) => Ok(await service.GetAsync(id));

    [HttpPost]
    [ProducesResponseType<ReportReasonTemplateResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(SaveReportReasonTemplateDto dto) => Ok(await service.CreateAsync(dto));

    [HttpPut("{id:int}")]
    [ProducesResponseType<ReportReasonTemplateResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(int id, SaveReportReasonTemplateDto dto) => Ok(await service.UpdateAsync(id, dto));

    [HttpPatch("{id:int}/activate")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Activate(int id)
    {
        await service.SetActiveAsync(id, true);
        return NoContent();
    }

    [HttpPatch("{id:int}/deactivate")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Deactivate(int id)
    {
        await service.SetActiveAsync(id, false);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(int id)
    {
        await service.DeleteAsync(id);
        return NoContent();
    }
}
