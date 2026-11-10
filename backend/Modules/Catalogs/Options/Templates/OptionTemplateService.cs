using System.ComponentModel.DataAnnotations;
using ef;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

// ---------- DTO ----------
public class OptionTemplateUpsertDto
{
    [Required, StringLength(50)] public string Name { get; set; } = null!;
    public int? SortOrder { get; set; }
    // Tạo: danh sách giá trị theo thứ tự. Sửa: bỏ qua (giá trị sửa riêng)
    public List<string> Values { get; set; } = [];
}

public class OptionTemplateValueUpsertDto
{
    [Required, StringLength(100)] public string Value { get; set; } = null!;
    public int? SortOrder { get; set; }
}

public class OptionTemplateValueDto
{
    public int TemplateValueId { get; set; }
    public string Value { get; set; } = "";
    public int SortOrder { get; set; }
}

public class OptionTemplateDto
{
    public int TemplateId { get; set; }
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    public List<OptionTemplateValueDto> Values { get; set; } = [];
}

public class CategoryAttributeInputDto
{
    [Range(1, int.MaxValue)] public int AttributeId { get; set; }
    public AttributeLevel Level { get; set; }
    public bool IsRequired { get; set; }
}

public class CategoryAttributeDto
{
    public int AttributeId { get; set; }
    public string Name { get; set; } = "";
    public string? Unit { get; set; }
    public AttributeDataType DataType { get; set; }
    public AttributeLevel Level { get; set; }
    public bool IsRequired { get; set; }
    public int SortOrder { get; set; }
}

public class CategoryTemplatesDto
{
    public int CategoryId { get; set; }
    public List<OptionTemplateDto> Options { get; set; } = [];
    public List<CategoryAttributeDto> Attributes { get; set; } = [];
}

// ---------- Service ----------
public interface IOptionTemplateService
{
    Task<List<OptionTemplateDto>> GetAllAsync(CancellationToken ct = default);
    Task<OptionTemplateDto> GetAsync(int id, CancellationToken ct = default);
    Task<OptionTemplateDto> CreateAsync(OptionTemplateUpsertDto dto, CancellationToken ct = default);
    Task<OptionTemplateDto> UpdateAsync(int id, OptionTemplateUpsertDto dto, CancellationToken ct = default);
    Task DeleteAsync(int id, CancellationToken ct = default);
    Task<OptionTemplateDto> AddValueAsync(int id, OptionTemplateValueUpsertDto dto, CancellationToken ct = default);
    Task<OptionTemplateDto> UpdateValueAsync(int valueId, OptionTemplateValueUpsertDto dto, CancellationToken ct = default);
    Task<OptionTemplateDto> DeleteValueAsync(int valueId, CancellationToken ct = default);
    Task<CategoryTemplatesDto> SetCategoryOptionTemplatesAsync(int categoryId, List<int> templateIds, CancellationToken ct = default);
    Task<CategoryTemplatesDto> SetCategoryAttributesAsync(int categoryId, List<CategoryAttributeInputDto> attributes, CancellationToken ct = default);
    Task<CategoryTemplatesDto> GetCategoryTemplatesAsync(int categoryId, CancellationToken ct = default);
    // Một chỗ cho luật "thông số bắt buộc của danh mục" theo cấp: tên các thông số bắt buộc của cấp đó không có trong attributeIds.
    // Cấp sản phẩm: tạo sản phẩm, đổi danh mục, xóa thông số sản phẩm. Cấp phiên bản (user 2026-11-05): tạo phiên bản
    // (lẻ / sinh tổ hợp / mặc định), đổi danh mục, xóa thông số phiên bản. Danh mục lạ → 404.
    Task<List<string>> MissingRequiredAttributesAsync(int categoryId, IEnumerable<int> attributeIds, AttributeLevel level = AttributeLevel.Product,
        CancellationToken ct = default);
}

public class OptionTemplateService(StoreDbContext db) : IOptionTemplateService
{
    public async Task<List<OptionTemplateDto>> GetAllAsync(CancellationToken ct = default) =>
        (await db.Set<OptionTemplate>().AsNoTracking().Include(x => x.Values).OrderBy(x => x.SortOrder).ThenBy(x => x.Name).ToListAsync(ct))
        .Select(ToDto).ToList();

    public async Task<OptionTemplateDto> GetAsync(int id, CancellationToken ct = default) => ToDto(await LoadAsync(id, ct));

    public async Task<OptionTemplateDto> CreateAsync(OptionTemplateUpsertDto dto, CancellationToken ct = default)
    {
        var name = Required(dto.Name, "Tên mẫu option");
        await EnsureUniqueNameAsync(name, null, ct);
        var values = CleanValues(dto.Values);

        var template = new OptionTemplate
        {
            Name = name,
            SortOrder = dto.SortOrder ?? await db.Set<OptionTemplate>().CountAsync(ct),
            CreatedAt = DateTime.UtcNow,
            Values = values.Select((v, i) => new OptionTemplateValue { Value = v, SortOrder = i }).ToList()
        };
        db.Set<OptionTemplate>().Add(template);
        await db.SaveChangesAsync(ct);
        return ToDto(template);
    }

    public async Task<OptionTemplateDto> UpdateAsync(int id, OptionTemplateUpsertDto dto, CancellationToken ct = default)
    {
        var template = await LoadAsync(id, ct);
        var name = Required(dto.Name, "Tên mẫu option");
        await EnsureUniqueNameAsync(name, id, ct);
        template.Name = name;
        if (dto.SortOrder.HasValue)
            template.SortOrder = dto.SortOrder.Value;
        await db.SaveChangesAsync(ct);
        return ToDto(template);
    }

    // Xóa mẫu: gỡ liên kết truy vết ở sản phẩm (bản sao của sản phẩm giữ nguyên), bỏ khỏi danh mục
    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        var template = await LoadAsync(id, ct);
        var valueIds = template.Values.Select(x => x.Id).ToList();
        await db.Set<OptionValue>().Where(x => x.OptionTemplateValueId != null && valueIds.Contains(x.OptionTemplateValueId.Value))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.OptionTemplateValueId, (int?)null), ct);
        await db.Set<ProductOptions>().Where(x => x.OptionTemplateId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.OptionTemplateId, (int?)null), ct);
        db.Set<OptionTemplate>().Remove(template);
        await db.SaveChangesAsync(ct);
    }

    public async Task<OptionTemplateDto> AddValueAsync(int id, OptionTemplateValueUpsertDto dto, CancellationToken ct = default)
    {
        var template = await LoadAsync(id, ct);
        var value = Required(dto.Value, "Giá trị");
        if (template.Values.Any(x => x.Value == value))
            throw new ConflictException("Mẫu đã có giá trị này.");
        template.Values.Add(new OptionTemplateValue
        {
            Value = value,
            SortOrder = dto.SortOrder ?? (template.Values.Count == 0 ? 0 : template.Values.Max(x => x.SortOrder) + 1)
        });
        await db.SaveChangesAsync(ct);
        return ToDto(template);
    }

    // Đổi tên giá trị mẫu chỉ đổi gợi ý cho lần dùng sau; giá trị đã sao chép vào sản phẩm giữ nguyên
    public async Task<OptionTemplateDto> UpdateValueAsync(int valueId, OptionTemplateValueUpsertDto dto, CancellationToken ct = default)
    {
        var template = await LoadByValueAsync(valueId, ct);
        var row = template.Values.Single(x => x.Id == valueId);
        var value = Required(dto.Value, "Giá trị");
        if (template.Values.Any(x => x.Id != valueId && x.Value == value))
            throw new ConflictException("Mẫu đã có giá trị này.");
        row.Value = value;
        if (dto.SortOrder.HasValue)
            row.SortOrder = dto.SortOrder.Value;
        await db.SaveChangesAsync(ct);
        return ToDto(template);
    }

    public async Task<OptionTemplateDto> DeleteValueAsync(int valueId, CancellationToken ct = default)
    {
        var template = await LoadByValueAsync(valueId, ct);
        await db.Set<OptionValue>().Where(x => x.OptionTemplateValueId == valueId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.OptionTemplateValueId, (int?)null), ct);
        var row = template.Values.Single(x => x.Id == valueId);
        template.Values.Remove(row);
        db.Set<OptionTemplateValue>().Remove(row);
        await db.SaveChangesAsync(ct);
        return ToDto(template);
    }

    // Danh mục gợi ý các mẫu theo thứ tự gửi lên (thay toàn bộ)
    public async Task<CategoryTemplatesDto> SetCategoryOptionTemplatesAsync(int categoryId, List<int> templateIds, CancellationToken ct = default)
    {
        await EnsureCategoryAsync(categoryId, ct);
        var ids = (templateIds ?? []).Distinct().ToList();
        if (await db.Set<OptionTemplate>().CountAsync(x => ids.Contains(x.Id), ct) != ids.Count)
            throw new BadRequestException("Có mẫu option không tồn tại.");

        db.Set<CategoryOptionTemplate>().RemoveRange(await db.Set<CategoryOptionTemplate>().Where(x => x.CategoryId == categoryId).ToListAsync(ct));
        db.Set<CategoryOptionTemplate>().AddRange(ids.Select((id, i) => new CategoryOptionTemplate { CategoryId = categoryId, OptionTemplateId = id, SortOrder = i }));
        await db.SaveChangesAsync(ct);
        return await GetCategoryTemplatesAsync(categoryId, ct);
    }

    public async Task<CategoryTemplatesDto> SetCategoryAttributesAsync(int categoryId, List<CategoryAttributeInputDto> attributes, CancellationToken ct = default)
    {
        await EnsureCategoryAsync(categoryId, ct);
        var items = attributes ?? [];
        if (items.GroupBy(x => x.AttributeId).Any(g => g.Count() > 1))
            throw new BadRequestException("Mỗi thông số chỉ xuất hiện một lần trong danh mục.");
        var ids = items.Select(x => x.AttributeId).ToList();
        if (await db.Set<Attribute>().CountAsync(x => ids.Contains(x.Id), ct) != ids.Count)
            throw new BadRequestException("Có thông số (attribute) không tồn tại.");

        db.Set<CategoryAttribute>().RemoveRange(await db.Set<CategoryAttribute>().Where(x => x.CategoryId == categoryId).ToListAsync(ct));
        db.Set<CategoryAttribute>().AddRange(items.Select((x, i) => new CategoryAttribute
            { CategoryId = categoryId, AttributeId = x.AttributeId, Level = x.Level, IsRequired = x.IsRequired, SortOrder = i }));
        await db.SaveChangesAsync(ct);
        return await GetCategoryTemplatesAsync(categoryId, ct);
    }

    public async Task<CategoryTemplatesDto> GetCategoryTemplatesAsync(int categoryId, CancellationToken ct = default)
    {
        await EnsureCategoryAsync(categoryId, ct);
        var options = await db.Set<CategoryOptionTemplate>().AsNoTracking()
            .Where(x => x.CategoryId == categoryId)
            .Include(x => x.OptionTemplate).ThenInclude(x => x.Values)
            .OrderBy(x => x.SortOrder).ToListAsync(ct);
        var attributes = await db.Set<CategoryAttribute>().AsNoTracking()
            .Where(x => x.CategoryId == categoryId).Include(x => x.Attribute)
            .OrderBy(x => x.SortOrder).ToListAsync(ct);

        return new CategoryTemplatesDto
        {
            CategoryId = categoryId,
            Options = options.Select(x => ToDto(x.OptionTemplate)).ToList(),
            Attributes = attributes.Select(x => new CategoryAttributeDto
            {
                AttributeId = x.AttributeId,
                Name = x.Attribute.Name,
                Unit = x.Attribute.Unit,
                DataType = x.Attribute.DataType,
                Level = x.Level,
                IsRequired = x.IsRequired,
                SortOrder = x.SortOrder
            }).ToList()
        };
    }

    public async Task<List<string>> MissingRequiredAttributesAsync(int categoryId, IEnumerable<int> attributeIds, AttributeLevel level = AttributeLevel.Product,
        CancellationToken ct = default)
    {
        var present = attributeIds.ToHashSet();
        return (await GetCategoryTemplatesAsync(categoryId, ct)).Attributes
            .Where(x => x.IsRequired && x.Level == level && !present.Contains(x.AttributeId))
            .Select(x => x.Name)
            .ToList();
    }

    private async Task EnsureCategoryAsync(int categoryId, CancellationToken ct)
    {
        if (!await db.Set<es.Category>().AnyAsync(x => x.Id == categoryId, ct))
            throw new NotFoundException("Không tìm thấy danh mục.");
    }

    private async Task EnsureUniqueNameAsync(string name, int? exceptId, CancellationToken ct)
    {
        if (await db.Set<OptionTemplate>().AnyAsync(x => x.Name == name && x.Id != exceptId, ct))
            throw new ConflictException("Đã có mẫu option cùng tên.");
    }

    private async Task<OptionTemplate> LoadAsync(int id, CancellationToken ct) =>
        await db.Set<OptionTemplate>().Include(x => x.Values).FirstOrDefaultAsync(x => x.Id == id, ct)
        ?? throw new NotFoundException("Không tìm thấy mẫu option.");

    private async Task<OptionTemplate> LoadByValueAsync(int valueId, CancellationToken ct)
    {
        var templateId = await db.Set<OptionTemplateValue>().Where(x => x.Id == valueId).Select(x => (int?)x.OptionTemplateId).FirstOrDefaultAsync(ct)
                         ?? throw new NotFoundException("Không tìm thấy giá trị mẫu.");
        return await LoadAsync(templateId, ct);
    }

    private static string Required(string? value, string label) =>
        string.IsNullOrWhiteSpace(value) ? throw new BadRequestException($"{label} không được để trống.") : value.Trim();

    private static List<string> CleanValues(List<string>? values) =>
        (values ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct().ToList();

    private static OptionTemplateDto ToDto(OptionTemplate x) => new()
    {
        TemplateId = x.Id,
        Name = x.Name,
        SortOrder = x.SortOrder,
        Values = x.Values.OrderBy(v => v.SortOrder).ThenBy(v => v.Id)
            .Select(v => new OptionTemplateValueDto { TemplateValueId = v.Id, Value = v.Value, SortOrder = v.SortOrder }).ToList()
    };
}

// ---------- API ----------
[ApiController]
[Authorize(Roles = "Admin")]
public class OptionTemplatesController(IOptionTemplateService templates) : ControllerBase
{
    [HttpGet("api/admin/option-templates")]
    [ProducesResponseType<List<OptionTemplateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(CancellationToken ct) => Ok(await templates.GetAllAsync(ct));

    [HttpGet("api/admin/option-templates/{id:int}")]
    [ProducesResponseType<OptionTemplateDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(int id, CancellationToken ct) => Ok(await templates.GetAsync(id, ct));

    [HttpPost("api/admin/option-templates")]
    [ProducesResponseType<OptionTemplateDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(OptionTemplateUpsertDto dto, CancellationToken ct) => Ok(await templates.CreateAsync(dto, ct));

    [HttpPut("api/admin/option-templates/{id:int}")]
    [ProducesResponseType<OptionTemplateDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(int id, OptionTemplateUpsertDto dto, CancellationToken ct) => Ok(await templates.UpdateAsync(id, dto, ct));

    [HttpDelete("api/admin/option-templates/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await templates.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpPost("api/admin/option-templates/{id:int}/values")]
    [ProducesResponseType<OptionTemplateDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AddValue(int id, OptionTemplateValueUpsertDto dto, CancellationToken ct) => Ok(await templates.AddValueAsync(id, dto, ct));

    [HttpPut("api/admin/option-template-values/{valueId:int}")]
    [ProducesResponseType<OptionTemplateDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateValue(int valueId, OptionTemplateValueUpsertDto dto, CancellationToken ct) => Ok(await templates.UpdateValueAsync(valueId, dto, ct));

    [HttpDelete("api/admin/option-template-values/{valueId:int}")]
    [ProducesResponseType<OptionTemplateDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteValue(int valueId, CancellationToken ct) => Ok(await templates.DeleteValueAsync(valueId, ct));

    [HttpGet("api/admin/categories/{categoryId:int}/templates")]
    [ProducesResponseType<CategoryTemplatesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CategoryTemplates(int categoryId, CancellationToken ct) => Ok(await templates.GetCategoryTemplatesAsync(categoryId, ct));

    [HttpPut("api/admin/categories/{categoryId:int}/option-templates")]
    [ProducesResponseType<CategoryTemplatesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetCategoryOptions(int categoryId, List<int> templateIds, CancellationToken ct) =>
        Ok(await templates.SetCategoryOptionTemplatesAsync(categoryId, templateIds, ct));

    [HttpPut("api/admin/categories/{categoryId:int}/attributes")]
    [ProducesResponseType<CategoryTemplatesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetCategoryAttributes(int categoryId, List<CategoryAttributeInputDto> attributes, CancellationToken ct) =>
        Ok(await templates.SetCategoryAttributesAsync(categoryId, attributes, ct));
}
