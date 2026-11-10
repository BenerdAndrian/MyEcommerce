using ef;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// s15v KS1 = (b) (design/refund-payouts.md §5, user duyệt 2026-10-29): hàng khắc sẵn là biến thể có tồn riêng. Khắc trước một lô = chuyển
// đổi tồn MỘT bước tại một kho: biến thể nguồn (hàng trơn) −N, biến thể đích (đã khắc tên X) +N, giá vốn đích = giá vốn nguồn + chi phí làm
// thêm / đơn vị (bình quân liên hoàn như nhập hàng). Thay cho 2 lần điều chỉnh kho rời nhau. Tỉ lệ 1 : 1 (công thức nhiều nguyên liệu = F&B sau).
public class StockConversion : Entity
{
    public int WarehouseId { get; set; }
    public int FromVariantId { get; set; }
    public int ToVariantId { get; set; }
    public int Quantity { get; set; }
    // Giá vốn nguồn lúc chuyển (null = nguồn chưa có giá vốn) + chi phí làm thêm / đơn vị (công khắc…)
    public decimal? SourceUnitCost { get; set; }
    public decimal? ExtraUnitCost { get; set; }
    public string Reason { get; set; } = null!;
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class StockConversionConfiguration : IEntityTypeConfiguration<StockConversion>
{
    public void Configure(EntityTypeBuilder<StockConversion> builder)
    {
        builder.ToTable("StockConversions");
        builder.Property(x => x.SourceUnitCost).HasPrecision(18, 4);
        builder.Property(x => x.ExtraUnitCost).HasPrecision(18, 4);
        builder.Property(x => x.Reason).HasMaxLength(StockConversionRules.MaxReasonLength).IsRequired();
        builder.HasIndex(x => new { x.WarehouseId, x.CreatedAt });
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProductVariants>().WithMany().HasForeignKey(x => x.FromVariantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProductVariants>().WithMany().HasForeignKey(x => x.ToVariantId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class StockConversionCreateDto
{
    public int WarehouseId { get; set; }
    public int FromVariantId { get; set; }
    public int ToVariantId { get; set; }
    public int Quantity { get; set; }
    public decimal? ExtraUnitCost { get; set; }
    public string? Reason { get; set; }
}

public class StockConversionDto
{
    public int ConversionId { get; set; }
    public int WarehouseId { get; set; }
    public int FromVariantId { get; set; }
    public int ToVariantId { get; set; }
    public int Quantity { get; set; }
    public decimal? SourceUnitCost { get; set; }
    public decimal? ExtraUnitCost { get; set; }
    public string Reason { get; set; } = "";
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
}

public static class StockConversionRules
{
    public const int MaxReasonLength = 255;
    public const int MaxQuantity = 100_000;

    public static (int Quantity, decimal? ExtraUnitCost, string Reason) Validate(StockConversionCreateDto dto)
    {
        if (dto.FromVariantId <= 0 || dto.ToVariantId <= 0 || dto.WarehouseId <= 0)
            throw new BadRequestException("Chọn kho, hàng nguồn và hàng đích.");
        if (dto.FromVariantId == dto.ToVariantId)
            throw new BadRequestException("Hàng nguồn và hàng đích phải khác nhau.");
        if (dto.Quantity is <= 0 or > MaxQuantity)
            throw new BadRequestException($"Số lượng chuyển đổi từ 1 đến {MaxQuantity:N0}.");
        if (dto.ExtraUnitCost < 0)
            throw new BadRequestException("Chi phí làm thêm không được âm.");
        var reason = dto.Reason?.Trim();
        if (string.IsNullOrEmpty(reason))
            throw new BadRequestException("Ghi lý do chuyển đổi (vd. \"Khắc sẵn tên Minh\").");
        if (reason.Length > MaxReasonLength)
            throw new BadRequestException($"Lý do tối đa {MaxReasonLength} ký tự.");
        return (dto.Quantity, dto.ExtraUnitCost is { } extra ? Math.Round(extra, InventoryCostRules.CostDecimals, MidpointRounding.AwayFromZero) : null, reason);
    }

    // Giá vốn đích của lô: nguồn + làm thêm; chưa biết giá nguồn → chỉ phần làm thêm (nếu có), không có gì → null (giữ bình quân đích)
    public static decimal? TargetUnitCost(decimal? sourceCost, decimal? extraCost) =>
        sourceCost is null && extraCost is null ? null : (sourceCost ?? 0m) + (extraCost ?? 0m);
}

public interface IStockConversionService
{
    Task<StockConversionDto> ConvertAsync(StockConversionCreateDto dto, CancellationToken ct = default);
    Task<List<StockConversionDto>> GetByWarehouseAsync(int warehouseId, CancellationToken ct = default);
}

public sealed class StockConversionService(
    StoreDbContext db, IInventoryService inventory, IStockOperators operators, ICurrentUserService currentUser, TimeProvider timeProvider) : IStockConversionService
{
    public async Task<StockConversionDto> ConvertAsync(StockConversionCreateDto dto, CancellationToken ct = default)
    {
        var (quantity, extra, reason) = StockConversionRules.Validate(dto);
        await EnsureAccessAsync(dto.WarehouseId, ct);
        var variants = await db.Set<ProductVariants>().AsNoTracking().Where(x => x.Id == dto.FromVariantId || x.Id == dto.ToVariantId).CountAsync(ct);
        if (variants != 2)
            throw new NotFoundException("Không tìm thấy hàng nguồn hoặc hàng đích.");

        var conversion = new StockConversion
        {
            WarehouseId = dto.WarehouseId, FromVariantId = dto.FromVariantId, ToVariantId = dto.ToVariantId, Quantity = quantity,
            ExtraUnitCost = extra, Reason = reason, CreatedByUserId = currentUser.UserId, CreatedAt = timeProvider.GetUtcNow().UtcDateTime
        };
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            db.Add(conversion);
            await db.SaveChangesAsync(ct);
            conversion.SourceUnitCost = await inventory.ConvertStockAsync(dto.FromVariantId, dto.ToVariantId, dto.WarehouseId, quantity, extra, conversion.Id, reason);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            throw new ConflictException("Tồn kho vừa thay đổi (đơn / quầy khác), vui lòng thử lại.");
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            throw;
        }
        return ToDto(conversion);
    }

    public async Task<List<StockConversionDto>> GetByWarehouseAsync(int warehouseId, CancellationToken ct = default)
    {
        await EnsureAccessAsync(warehouseId, ct);
        return (await db.Set<StockConversion>().AsNoTracking().Where(x => x.WarehouseId == warehouseId)
            .OrderByDescending(x => x.CreatedAt).Take(100).ToListAsync(ct)).Select(ToDto).ToList();
    }

    // Admin, hoặc người phụ trách kho đó (nhân viên kho / quản lý cửa hàng của kho) — cùng luật với điều chuyển
    private async Task EnsureAccessAsync(int warehouseId, CancellationToken ct)
    {
        if (!currentUser.IsInRole("Admin"))
            await operators.EnsureCanOperateAsync(warehouseId, ct);
    }

    private static StockConversionDto ToDto(StockConversion x) => new()
    {
        ConversionId = x.Id, WarehouseId = x.WarehouseId, FromVariantId = x.FromVariantId, ToVariantId = x.ToVariantId, Quantity = x.Quantity,
        SourceUnitCost = x.SourceUnitCost, ExtraUnitCost = x.ExtraUnitCost, Reason = x.Reason, CreatedByUserId = x.CreatedByUserId, CreatedAt = x.CreatedAt
    };
}

[ApiController]
[Authorize(Roles = "Admin,Warehouse," + StaffRoleNames.StoreManager)]
public class StockConversionController(IStockConversionService conversions) : ControllerBase
{
    [HttpPost("api/inventory/conversions")]
    [ProducesResponseType<StockConversionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Convert(StockConversionCreateDto dto, CancellationToken ct) => Ok(await conversions.ConvertAsync(dto, ct));

    [HttpGet("api/inventory/warehouses/{warehouseId:int}/conversions")]
    [ProducesResponseType<List<StockConversionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(int warehouseId, CancellationToken ct) => Ok(await conversions.GetByWarehouseAsync(warehouseId, ct));
}
