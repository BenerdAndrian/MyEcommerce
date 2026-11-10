using ef;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

public interface IReasonTemplateService
{
    Task<List<ReasonTemplateDto>> QueryAsync(ReasonPurpose? purpose, bool activeOnly);
    Task<ReasonTemplateDto> GetAsync(int id);
    Task<ReasonTemplateDto> CreateAsync(SaveReasonTemplateDto dto);
    Task<ReasonTemplateDto> UpdateAsync(int id, SaveReasonTemplateDto dto);
    Task SetActiveAsync(int id, bool active);
    Task DeleteAsync(int id);

    // Một chỗ biến lý do gửi lên thành chữ lưu vào bản ghi: chọn mẫu và/hoặc tự gõ (ReasonTextRules).
    // required = false: trả null khi không có gì (vd. lý do tùy chọn). Mẫu phải đúng nơi dùng và đang bật.
    Task<string?> ResolveAsync(ReasonPurpose purpose, ReasonInput? input, bool required = true);
}

public class ReasonTemplateService(StoreDbContext db, IUnitOfWork unitOfWork, TimeProvider clock) : IReasonTemplateService
{
    public async Task<List<ReasonTemplateDto>> QueryAsync(ReasonPurpose? purpose, bool activeOnly) =>
        (await db.Set<ReasonTemplate>().AsNoTracking()
            .Where(x => purpose == null || x.Purpose == purpose)
            .Where(x => !activeOnly || x.IsActive)
            .OrderBy(x => x.Purpose).ThenBy(x => x.SortOrder).ThenBy(x => x.Id)
            .ToListAsync())
        .Select(ToDto)
        .ToList();

    public async Task<ReasonTemplateDto> GetAsync(int id) => ToDto(await FindAsync(id));

    public async Task<ReasonTemplateDto> CreateAsync(SaveReasonTemplateDto dto)
    {
        var (title, text) = await ValidateAsync(dto, null);
        var template = new ReasonTemplate
        {
            Purpose = dto.Purpose,
            Title = title,
            Text = text,
            SortOrder = dto.SortOrder,
            IsActive = dto.IsActive,
            CreatedAt = clock.GetUtcNow().UtcDateTime
        };
        db.Add(template);
        await unitOfWork.SaveChangesAsync();
        return ToDto(template);
    }

    // Bản ghi cũ lưu chữ, không lưu id → sửa mẫu không đổi lịch sử
    public async Task<ReasonTemplateDto> UpdateAsync(int id, SaveReasonTemplateDto dto)
    {
        var template = await FindAsync(id);
        var (title, text) = await ValidateAsync(dto, id);
        template.Purpose = dto.Purpose;
        template.Title = title;
        template.Text = text;
        template.SortOrder = dto.SortOrder;
        template.IsActive = dto.IsActive;
        template.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await unitOfWork.SaveChangesAsync();
        return ToDto(template);
    }

    public async Task SetActiveAsync(int id, bool active)
    {
        var template = await FindAsync(id);
        if (template.IsActive == active)
            throw new BadRequestException(active ? "Mẫu lý do này đang bật." : "Mẫu lý do này đã tắt.");
        template.IsActive = active;
        template.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await unitOfWork.SaveChangesAsync();
    }

    // Xóa được (bản ghi nghiệp vụ lưu chữ). Lưu ý: nơi dùng không còn mẫu nào thì lần khởi động sau seeder thêm lại
    // bộ mặc định → muốn ẩn hết thì tắt thay vì xóa.
    public async Task DeleteAsync(int id)
    {
        db.Remove(await FindAsync(id));
        await unitOfWork.SaveChangesAsync();
    }

    public async Task<string?> ResolveAsync(ReasonPurpose purpose, ReasonInput? input, bool required = true)
    {
        string? templateText = null;
        if (input?.TemplateId is int templateId)
        {
            var template = await db.Set<ReasonTemplate>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == templateId)
                ?? throw new NotFoundException("Không tìm thấy mẫu lý do.");
            if (template.Purpose != purpose)
                throw new BadRequestException("Mẫu lý do không dùng cho thao tác này.");
            if (!template.IsActive)
                throw new BadRequestException("Mẫu lý do này đã tắt, hãy chọn mẫu khác hoặc tự nhập lý do.");
            templateText = template.Text;
        }

        var text = ReasonTextRules.Choose(input?.Text, templateText);
        if (string.IsNullOrEmpty(text))
        {
            if (required)
                throw new BadRequestException("Vui lòng chọn lý do có sẵn hoặc nhập lý do.");
            return null;
        }

        var max = ReasonPurposes.MaxLength(purpose);
        if (text.Length > max)
            throw new BadRequestException($"Lý do tối đa {max} ký tự.");
        return text;
    }

    private async Task<ReasonTemplate> FindAsync(int id) =>
        await db.Set<ReasonTemplate>().FirstOrDefaultAsync(x => x.Id == id)
        ?? throw new NotFoundException("Không tìm thấy mẫu lý do.");

    private async Task<(string Title, string Text)> ValidateAsync(SaveReasonTemplateDto dto, int? exceptId)
    {
        if (!ReasonPurposes.IsDefined(dto.Purpose))
            throw new BadRequestException("Nơi dùng lý do không hợp lệ.");
        var title = dto.Title?.Trim() ?? "";
        var text = dto.Text?.Trim() ?? "";
        if (title.Length == 0 || text.Length == 0)
            throw new BadRequestException("Mẫu lý do cần tiêu đề và nội dung.");
        // Chữ của mẫu phải vừa ô lý do của nơi dùng (vd. điều chỉnh tồn kho tối đa 100 ký tự)
        var max = ReasonPurposes.MaxLength(dto.Purpose);
        if (text.Length > max)
            throw new BadRequestException($"Nội dung mẫu cho \"{ReasonPurposes.Label(dto.Purpose)}\" tối đa {max} ký tự.");
        if (dto.SortOrder < 0)
            throw new BadRequestException("Thứ tự không được âm.");
        if (await db.Set<ReasonTemplate>().AnyAsync(x => x.Purpose == dto.Purpose && x.Title == title && x.Id != exceptId))
            throw new ConflictException("Đã có mẫu lý do cùng tiêu đề cho thao tác này.");
        return (title, text);
    }

    private static ReasonTemplateDto ToDto(ReasonTemplate x) => new()
    {
        ReasonTemplateId = x.Id,
        Purpose = x.Purpose,
        PurposeLabel = ReasonPurposes.Label(x.Purpose),
        Title = x.Title,
        Text = x.Text,
        SortOrder = x.SortOrder,
        IsActive = x.IsActive
    };
}

// Admin quản lý mẫu lý do của nhân viên
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/admin/reason-templates")]
public class ReasonTemplateAdminController(IReasonTemplateService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<List<ReasonTemplateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Query([FromQuery] ReasonPurpose? purpose, [FromQuery] bool activeOnly = false) =>
        Ok(await service.QueryAsync(purpose, activeOnly));

    [HttpGet("{id:int}")]
    [ProducesResponseType<ReasonTemplateDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(int id) => Ok(await service.GetAsync(id));

    [HttpPost]
    [ProducesResponseType<ReasonTemplateDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(SaveReasonTemplateDto dto) => Ok(await service.CreateAsync(dto));

    [HttpPut("{id:int}")]
    [ProducesResponseType<ReasonTemplateDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(int id, SaveReasonTemplateDto dto) => Ok(await service.UpdateAsync(id, dto));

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

// Nhân viên (Admin / kho) lấy mẫu đang bật của một thao tác để hiển thị cho chọn
[ApiController]
[Authorize(Roles = "Admin,Warehouse")]
[Route("api/reason-templates")]
public class ReasonTemplateController(IReasonTemplateService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<List<ReasonTemplateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Query([FromQuery] ReasonPurpose purpose) =>
        Ok(await service.QueryAsync(purpose, activeOnly: true));
}
