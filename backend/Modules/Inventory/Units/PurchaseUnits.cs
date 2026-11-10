using ef;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// s15v F&B 1e-1 (design/food-beverage.md FB4 (b)): đơn vị mua quy đổi về đơn vị gốc theo từng hàng (1 thùng = 30 gói, 1 vỉ = 10 trứng).
// Tồn / giá vốn / định lượng luôn theo đơn vị gốc; đơn mua hàng và phiếu nhập nhanh nhập được theo đơn vị mua (chụp tên + hệ số lên dòng).
// Dùng cho mọi hàng có tồn (không riêng nguyên liệu).
public class PurchaseUnit : Entity
{
    public int ProductVariantId { get; set; }
    public string Name { get; set; } = null!;
    // Số đơn vị gốc trong 1 đơn vị mua (≥ 2)
    public int Factor { get; set; }
    // Không xóa (dòng mua cũ chụp lại): bỏ khỏi danh sách = tắt
    public bool IsActive { get; set; } = true;
}

public class PurchaseUnitConfiguration : IEntityTypeConfiguration<PurchaseUnit>
{
    public void Configure(EntityTypeBuilder<PurchaseUnit> builder)
    {
        builder.ToTable("PurchaseUnits");
        builder.Property(x => x.Name).HasMaxLength(PurchaseUnitRules.MaxNameLength).IsRequired();
        builder.Property(x => x.IsActive).HasDefaultValue(true);
        builder.HasIndex(x => new { x.ProductVariantId, x.Name }).IsUnique();
        builder.HasOne<ProductVariants>().WithMany().HasForeignKey(x => x.ProductVariantId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class PurchaseUnitDto
{
    public int PurchaseUnitId { get; set; }
    public string Name { get; set; } = "";
    public int Factor { get; set; }
    public bool IsActive { get; set; }
}

public class PurchaseUnitUpsertDto
{
    public string Name { get; set; } = "";
    public int Factor { get; set; }
}

// Đơn vị mua đã giải của một dòng (bản chụp lên dòng mua)
public sealed record ResolvedPurchaseUnit(int PurchaseUnitId, string Name, int Factor);

// Số lượng của một dòng mua (PO, phiếu mua nhanh): Unit null = nhập theo đơn vị gốc
public sealed record PurchaseLineQuantity(ResolvedPurchaseUnit? Unit, int? PurchaseQty, int BaseQty);

public static class PurchaseUnitRules
{
    public const int MaxNameLength = 50;
    public const int MaxFactor = 100_000;
    public const int MaxUnitsPerVariant = 10;

    public static string? Validate(IReadOnlyList<PurchaseUnitUpsertDto> units)
    {
        if (units.Count > MaxUnitsPerVariant)
            return $"Tối đa {MaxUnitsPerVariant} đơn vị mua mỗi hàng.";
        if (units.Any(x => string.IsNullOrWhiteSpace(x.Name) || x.Name.Trim().Length > MaxNameLength))
            return $"Tên đơn vị mua từ 1 đến {MaxNameLength} ký tự.";
        if (units.GroupBy(x => x.Name.Trim(), StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
            return "Tên đơn vị mua không được trùng.";
        return units.Any(x => x.Factor < 2 || x.Factor > MaxFactor)
            ? $"Hệ số quy đổi từ 2 đến {MaxFactor} đơn vị gốc."
            : null;
    }

    // Chặn tràn số ở biên đầu vào để trả 400 thay vì lỗi máy chủ.
    public static int BaseQuantity(int purchaseQuantity, int factor)
    {
        if (purchaseQuantity <= 0 || factor < 2 || factor > MaxFactor || (long)purchaseQuantity * factor > int.MaxValue)
            throw new BadRequestException("Số lượng mua hoặc hệ số quy đổi không hợp lệ / quá lớn.");
        return purchaseQuantity * factor;
    }

    // API sửa số đặt vẫn nhận đơn vị gốc; dòng mua theo thùng phải giữ nguyên số thùng nguyên.
    public static int PurchaseQuantity(int baseQuantity, int factor)
    {
        if (baseQuantity < 0 || factor < 2 || baseQuantity % factor != 0)
            throw new BadRequestException("Số lượng đặt phải là bội số của hệ số đơn vị mua đã chụp trên PO.");
        return baseQuantity / factor;
    }

    // Đơn giá gốc (hiển thị / ước giá vốn) từ đơn giá theo đơn vị mua; tiền dòng luôn tính theo đơn vị mua cho đúng
    public static decimal BaseUnitPrice(decimal purchaseUnitPrice, int factor) =>
        Math.Round(purchaseUnitPrice / factor, 2, MidpointRounding.AwayFromZero);
}

public interface IPurchaseUnitService
{
    Task<List<PurchaseUnitDto>> GetAsync(int productVariantId, bool activeOnly, CancellationToken ct = default);
    // Thay cả danh sách: tên đã có → cập nhật hệ số + bật; tên mới → thêm; không gửi lên → tắt
    Task<List<PurchaseUnitDto>> SetAsync(int productVariantId, List<PurchaseUnitUpsertDto> units, CancellationToken ct = default);
    // Đơn vị đang bật của đúng hàng; sai hàng / đã tắt → 400
    Task<ResolvedPurchaseUnit> ResolveAsync(int productVariantId, int purchaseUnitId, CancellationToken ct = default);
    // 1e-2: một chỗ cho mọi dòng mua — số gốc, hoặc đơn vị mua + số đơn vị (số gốc = số × hệ số; số gốc gửi kèm ≠ 0 phải khớp)
    Task<PurchaseLineQuantity> ResolveQuantityAsync(int productVariantId, int? purchaseUnitId, int? purchaseQty, int baseQty, CancellationToken ct = default);
}

public sealed class PurchaseUnitService(StoreDbContext db) : IPurchaseUnitService
{
    public async Task<List<PurchaseUnitDto>> GetAsync(int productVariantId, bool activeOnly, CancellationToken ct = default) =>
        await db.Set<PurchaseUnit>().AsNoTracking().Where(x => x.ProductVariantId == productVariantId && (!activeOnly || x.IsActive))
            .OrderBy(x => x.Factor).Select(x => new PurchaseUnitDto { PurchaseUnitId = x.Id, Name = x.Name, Factor = x.Factor, IsActive = x.IsActive })
            .ToListAsync(ct);

    public async Task<List<PurchaseUnitDto>> SetAsync(int productVariantId, List<PurchaseUnitUpsertDto> units, CancellationToken ct = default)
    {
        units ??= [];
        if (PurchaseUnitRules.Validate(units) is { } error)
            throw new BadRequestException(error);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Khóa một hàng cố định trước khi thay cả danh sách: hai lần PUT không trộn các đơn vị của nhau.
        if (await db.Set<ProductVariants>().Where(x => x.Id == productVariantId && x.Product.StockTracking == ProductStockTracking.Stocked)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.SKU, x => x.SKU), ct) == 0)
            throw new BadRequestException("Chỉ hàng có tồn riêng mới có đơn vị mua.");
        var existing = await db.Set<PurchaseUnit>().Where(x => x.ProductVariantId == productVariantId).ToListAsync(ct);
        foreach (var old in existing)
            old.IsActive = false;
        foreach (var input in units)
        {
            var name = input.Name.Trim();
            var unit = existing.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            if (unit == null)
                db.Add(new PurchaseUnit { ProductVariantId = productVariantId, Name = name, Factor = input.Factor });
            else
                (unit.Name, unit.Factor, unit.IsActive) = (name, input.Factor, true);
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetAsync(productVariantId, activeOnly: false, ct);
    }

    public async Task<ResolvedPurchaseUnit> ResolveAsync(int productVariantId, int purchaseUnitId, CancellationToken ct = default) =>
        await db.Set<PurchaseUnit>().AsNoTracking()
            .Where(x => x.Id == purchaseUnitId && x.ProductVariantId == productVariantId && x.IsActive)
            .Select(x => new ResolvedPurchaseUnit(x.Id, x.Name, x.Factor)).SingleOrDefaultAsync(ct)
        ?? throw new BadRequestException("Đơn vị mua không thuộc hàng này hoặc đã tắt.");

    public async Task<PurchaseLineQuantity> ResolveQuantityAsync(int productVariantId, int? purchaseUnitId, int? purchaseQty, int baseQty, CancellationToken ct = default)
    {
        if (purchaseUnitId is not { } unitId)
        {
            if (purchaseQty != null)
                throw new BadRequestException("Số lượng mua cần đi kèm đơn vị mua.");
            return baseQty > 0 ? new PurchaseLineQuantity(null, null, baseQty) : throw new BadRequestException("Số lượng phải lớn hơn 0.");
        }
        if (purchaseQty is not { } quantity || quantity <= 0)
            throw new BadRequestException("Nhập theo đơn vị mua cần số lượng mua lớn hơn 0.");
        var unit = await ResolveAsync(productVariantId, unitId, ct);
        var total = PurchaseUnitRules.BaseQuantity(quantity, unit.Factor);
        if (baseQty != 0 && baseQty != total)
            throw new BadRequestException("Số lượng gốc không khớp số lượng mua nhân hệ số quy đổi.");
        return new PurchaseLineQuantity(unit, quantity, total);
    }
}

// Admin cấu hình; người lập đơn mua / phiếu nhập (Admin, StoreManager, Warehouse) xem đơn vị đang bật
[ApiController]
public class PurchaseUnitController(IPurchaseUnitService units) : ControllerBase
{
    [Authorize(Roles = "Admin,StoreManager,Warehouse")]
    [HttpGet("api/variants/{productVariantId:int}/purchase-units")]
    [ProducesResponseType<List<PurchaseUnitDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(int productVariantId, CancellationToken ct) => Ok(await units.GetAsync(productVariantId, activeOnly: true, ct));

    [Authorize(Roles = "Admin")]
    [HttpGet("api/admin/variants/{productVariantId:int}/purchase-units")]
    [ProducesResponseType<List<PurchaseUnitDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(int productVariantId, CancellationToken ct) => Ok(await units.GetAsync(productVariantId, activeOnly: false, ct));

    [Authorize(Roles = "Admin")]
    [HttpPut("api/admin/variants/{productVariantId:int}/purchase-units")]
    [ProducesResponseType<List<PurchaseUnitDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Set(int productVariantId, List<PurchaseUnitUpsertDto> body, CancellationToken ct) =>
        Ok(await units.SetAsync(productVariantId, body, ct));
}
