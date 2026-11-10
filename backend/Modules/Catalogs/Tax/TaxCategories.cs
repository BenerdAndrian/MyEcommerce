using ef;
using es;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// E4 (user duyệt 2026-10-27): thuế suất theo nhóm hàng. Sản phẩm → nhóm thuế của sản phẩm, không có thì của danh mục,
// không có nữa thì Invoices.VatRatePercent. Snapshot lên dòng hóa đơn. Quy định đổi (vd. giảm thuế tạm thời) = sửa bảng.
public class TaxCategory : BaseEntity
{
    // Mã ngắn (vd. "VAT10", "VAT8", "KCT") gửi nhà cung cấp hóa đơn
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public decimal RatePercent { get; set; }
    // Không chịu thuế GTGT (in "KCT", khác thuế suất 0 %)
    public bool NotSubjectToVat { get; set; }
    public bool IsActive { get; set; } = true;
}

public class TaxCategoryConfiguration : IEntityTypeConfiguration<TaxCategory>
{
    public void Configure(EntityTypeBuilder<TaxCategory> builder)
    {
        builder.ToTable("TaxCategories");
        builder.Property(x => x.Code).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
        builder.Property(x => x.RatePercent).HasPrecision(5, 2);
        builder.HasIndex(x => x.Code).IsUnique();
        builder.HasMany<Category>().WithOne().HasForeignKey(x => x.TaxCategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany<Product>().WithOne().HasForeignKey(x => x.TaxCategoryId).OnDelete(DeleteBehavior.Restrict);
    }
}

// Thuế áp cho một dòng hàng
public sealed record TaxRate(decimal RatePercent, bool NotSubjectToVat, string? Code)
{
    public static TaxRate Default(decimal ratePercent) => new(ratePercent, false, null);
}

public static class TaxRateRules
{
    // Một chỗ chọn thuế cho dòng hàng: sản phẩm > danh mục > mặc định
    public static TaxRate Resolve(TaxCategory? product, TaxCategory? category, TaxRate fallback) =>
        product is { IsActive: true } p ? Of(p)
        : category is { IsActive: true } c ? Of(c)
        : fallback;

    public static TaxRate Of(TaxCategory x) => new(x.NotSubjectToVat ? 0 : x.RatePercent, x.NotSubjectToVat, x.Code);

    public static void Validate(string? code, string? name, decimal ratePercent, bool notSubjectToVat)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Trim().Length > 20)
            throw new BadRequestException("Mã nhóm thuế bắt buộc, tối đa 20 ký tự.");
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100)
            throw new BadRequestException("Tên nhóm thuế bắt buộc, tối đa 100 ký tự.");
        if (ratePercent is < 0 or > 100 || decimal.Round(ratePercent, 2) != ratePercent)
            throw new BadRequestException("Thuế suất từ 0 đến 100 %, tối đa 2 số lẻ.");
        if (notSubjectToVat && ratePercent != 0)
            throw new BadRequestException("Nhóm không chịu thuế GTGT phải có thuế suất 0.");
    }
}

public class TaxCategoryDto
{
    public int TaxCategoryId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal RatePercent { get; set; }
    public bool NotSubjectToVat { get; set; }
    public bool IsActive { get; set; }
}

public class TaxCategoryUpsertDto
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal RatePercent { get; set; }
    public bool NotSubjectToVat { get; set; }
    public bool IsActive { get; set; } = true;
}

public class TaxAssignmentDto
{
    // null = bỏ gán (dùng mặc định cấp trên)
    public int? TaxCategoryId { get; set; }
}

public interface ITaxCategoryService
{
    Task<List<TaxCategoryDto>> GetAllAsync(CancellationToken ct = default);
    Task<TaxCategoryDto> CreateAsync(TaxCategoryUpsertDto dto, CancellationToken ct = default);
    Task<TaxCategoryDto> UpdateAsync(int id, TaxCategoryUpsertDto dto, CancellationToken ct = default);
    Task AssignToCategoryAsync(int categoryId, int? taxCategoryId, CancellationToken ct = default);
    Task AssignToProductAsync(int productId, int? taxCategoryId, CancellationToken ct = default);
}

public class TaxCategoryService(StoreDbContext db) : ITaxCategoryService
{
    public async Task<List<TaxCategoryDto>> GetAllAsync(CancellationToken ct = default) =>
        (await db.Set<TaxCategory>().AsNoTracking().OrderBy(x => x.Code).ToListAsync(ct)).Select(ToDto).ToList();

    public async Task<TaxCategoryDto> CreateAsync(TaxCategoryUpsertDto dto, CancellationToken ct = default)
    {
        var entity = new TaxCategory { CreatedAt = DateTime.UtcNow };
        Apply(entity, dto);
        db.Add(entity);
        await SaveAsync(ct);
        return ToDto(entity);
    }

    public async Task<TaxCategoryDto> UpdateAsync(int id, TaxCategoryUpsertDto dto, CancellationToken ct = default)
    {
        var entity = await db.Set<TaxCategory>().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Không tìm thấy nhóm thuế.");
        Apply(entity, dto);
        await SaveAsync(ct);
        return ToDto(entity);
    }

    public async Task AssignToCategoryAsync(int categoryId, int? taxCategoryId, CancellationToken ct = default)
    {
        await EnsureActiveAsync(taxCategoryId, ct);
        if (await db.Set<Category>().Where(x => x.Id == categoryId).ExecuteUpdateAsync(x => x.SetProperty(c => c.TaxCategoryId, taxCategoryId), ct) == 0)
            throw new NotFoundException("Không tìm thấy danh mục.");
    }

    public async Task AssignToProductAsync(int productId, int? taxCategoryId, CancellationToken ct = default)
    {
        await EnsureActiveAsync(taxCategoryId, ct);
        if (await db.Set<Product>().Where(x => x.Id == productId).ExecuteUpdateAsync(x => x.SetProperty(p => p.TaxCategoryId, taxCategoryId), ct) == 0)
            throw new NotFoundException("Không tìm thấy sản phẩm.");
    }

    private async Task EnsureActiveAsync(int? taxCategoryId, CancellationToken ct)
    {
        if (taxCategoryId is { } id && !await db.Set<TaxCategory>().AnyAsync(x => x.Id == id && x.IsActive, ct))
            throw new BadRequestException("Nhóm thuế không tồn tại hoặc đang tắt.");
    }

    private static void Apply(TaxCategory entity, TaxCategoryUpsertDto dto)
    {
        TaxRateRules.Validate(dto.Code, dto.Name, dto.RatePercent, dto.NotSubjectToVat);
        entity.Code = dto.Code.Trim().ToUpperInvariant();
        entity.Name = dto.Name.Trim();
        entity.RatePercent = dto.RatePercent;
        entity.NotSubjectToVat = dto.NotSubjectToVat;
        entity.IsActive = dto.IsActive;
        entity.UpdatedAt = DateTime.UtcNow;
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (DbConstraintErrors.IsUniqueViolation(ex))
        {
            throw new ConflictException("Mã nhóm thuế đã tồn tại.");
        }
    }

    private static TaxCategoryDto ToDto(TaxCategory x) => new()
    {
        TaxCategoryId = x.Id, Code = x.Code, Name = x.Name, RatePercent = x.RatePercent, NotSubjectToVat = x.NotSubjectToVat, IsActive = x.IsActive
    };
}

[ApiController]
[Authorize(Roles = "Admin")]
public class TaxCategoryController(ITaxCategoryService taxes) : ControllerBase
{
    [HttpGet("api/admin/tax-categories")]
    [ProducesResponseType<List<TaxCategoryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(CancellationToken ct) => Ok(await taxes.GetAllAsync(ct));

    [HttpPost("api/admin/tax-categories")]
    [ProducesResponseType<TaxCategoryDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(TaxCategoryUpsertDto dto, CancellationToken ct) => Ok(await taxes.CreateAsync(dto, ct));

    [HttpPut("api/admin/tax-categories/{id:int}")]
    [ProducesResponseType<TaxCategoryDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(int id, TaxCategoryUpsertDto dto, CancellationToken ct) => Ok(await taxes.UpdateAsync(id, dto, ct));

    [HttpPut("api/admin/categories/{categoryId:int}/tax-category")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> AssignCategory(int categoryId, TaxAssignmentDto dto, CancellationToken ct)
    {
        await taxes.AssignToCategoryAsync(categoryId, dto.TaxCategoryId, ct);
        return NoContent();
    }

    [HttpPut("api/admin/products/{productId:int}/tax-category")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> AssignProduct(int productId, TaxAssignmentDto dto, CancellationToken ct)
    {
        await taxes.AssignToProductAsync(productId, dto.TaxCategoryId, ct);
        return NoContent();
    }
}
