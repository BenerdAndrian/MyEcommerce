using ef;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// s15v F&B 1c (design/food-beverage.md FB13, FB14, FB12): phiếu hao hụt / hủy hàng — hàng hư, hết hạn, đổ vỡ (nhân viên kiểm bằng mắt rồi lập),
// món đã làm bị hủy do quán, làm lại món. Dùng chung mọi shop (không riêng F&B): xuất khỏi phần còn trống của kho theo giá vốn bình quân
// lúc hủy (InventoryTransactionType.WriteOff), giá trị vào chi phí hao hụt. Caller kiểm quyền; service tham gia transaction của caller nếu có.
public enum StockWriteOffKind
{
    Disposal = 0,          // hủy hàng / nguyên liệu hư, hết hạn (FB13, FB14)
    PreparedCancel = 1,    // món đã làm / đang làm bị hủy do quán (FB12)
    Remake = 2             // làm lại món cho khách (FB12)
}

public class StockWriteOff : Entity
{
    public int WarehouseId { get; set; }
    public StockWriteOffKind Kind { get; set; }
    public int? OrderId { get; set; }
    public string Reason { get; set; } = null!;
    // ⚙️ Idempotency: bấm lại / gửi lại cùng khóa → trả phiếu đã có, không trừ kho hai lần (unique lọc khi có giá trị)
    public string? IdempotencyKey { get; set; }
    public decimal TotalCost { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<StockWriteOffLine> Lines { get; set; } = [];
}

public class StockWriteOffLine : Entity
{
    public int StockWriteOffId { get; set; }
    public int ProductVariantId { get; set; }
    public int Quantity { get; set; }
    // Giá vốn bình quân lúc hủy (null = hàng chưa có giá vốn)
    public decimal? UnitCost { get; set; }
}

public class StockWriteOffConfiguration : IEntityTypeConfiguration<StockWriteOff>, IEntityTypeConfiguration<StockWriteOffLine>
{
    public void Configure(EntityTypeBuilder<StockWriteOff> builder)
    {
        builder.ToTable("StockWriteOffs");
        builder.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(100);
        builder.Property(x => x.TotalCost).HasPrecision(18, 4);
        builder.HasIndex(x => new { x.WarehouseId, x.IdempotencyKey }).IsUnique().HasFilter("[IdempotencyKey] IS NOT NULL");
        builder.HasIndex(x => new { x.WarehouseId, x.CreatedAt });
        builder.HasIndex(x => x.OrderId);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.StockWriteOffId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<StockWriteOffLine> builder)
    {
        builder.ToTable("StockWriteOffLines");
        builder.Property(x => x.UnitCost).HasPrecision(18, 4);
        builder.HasIndex(x => new { x.StockWriteOffId, x.ProductVariantId }).IsUnique();
        builder.HasOne<ProductVariants>().WithMany().HasForeignKey(x => x.ProductVariantId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed record StockWriteOffRequest(int WarehouseId, StockWriteOffKind Kind, int? OrderId, string Reason,
    IReadOnlyList<(int VariantId, int Quantity)> Lines, string? IdempotencyKey);

public class StockWriteOffLineDto
{
    public int ProductVariantId { get; set; }
    public string Sku { get; set; } = "";
    public int Quantity { get; set; }
    public decimal? UnitCost { get; set; }
}

public class StockWriteOffDto
{
    public int StockWriteOffId { get; set; }
    public int WarehouseId { get; set; }
    public StockWriteOffKind Kind { get; set; }
    public int? OrderId { get; set; }
    public string Reason { get; set; } = "";
    public decimal TotalCost { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<StockWriteOffLineDto> Lines { get; set; } = [];
}

public static class StockWriteOffRules
{
    public const int MaxLines = 100;

    // null = hợp lệ: 1–100 dòng, mỗi hàng một dòng, số lượng dương
    public static string? Validate(IReadOnlyList<(int VariantId, int Quantity)> lines)
    {
        if (lines.Count == 0)
            return "Phiếu hủy cần ít nhất một dòng hàng.";
        if (lines.Count > MaxLines)
            return $"Phiếu hủy tối đa {MaxLines} dòng.";
        if (lines.GroupBy(x => x.VariantId).Any(g => g.Count() > 1))
            return "Mỗi hàng chỉ một dòng trong phiếu hủy.";
        return lines.Any(x => x.VariantId <= 0 || x.Quantity <= 0) ? "Mã hàng và số lượng hủy phải lớn hơn 0." : null;
    }

    public static decimal TotalCost(IEnumerable<(int Quantity, decimal? UnitCost)> lines) =>
        lines.Sum(x => x.Quantity * (x.UnitCost ?? 0m));
}

public interface IStockWriteOffService
{
    Task<StockWriteOffDto> CreateAsync(StockWriteOffRequest request, CancellationToken ct = default);
    Task<List<StockWriteOffDto>> ListAsync(int warehouseId, DateTime? from, DateTime? to, CancellationToken ct = default);
}

public sealed class StockWriteOffService(StoreDbContext db, IInventoryService inventory, ICurrentUserService currentUser, TimeProvider time)
    : IStockWriteOffService
{
    public async Task<StockWriteOffDto> CreateAsync(StockWriteOffRequest request, CancellationToken ct = default)
    {
        if (StockWriteOffRules.Validate(request.Lines) is { } error)
            throw new BadRequestException(error);
        var key = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : request.IdempotencyKey.Trim();
        if (key == null)
            throw new BadRequestException("Khóa idempotency là bắt buộc khi lập phiếu hủy / làm lại món.");
        if (key.Length > 100)
            throw new BadRequestException("Khóa idempotency tối đa 100 ký tự.");
        if (!Enum.IsDefined(request.Kind) || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 500)
            throw new BadRequestException("Loại phiếu hoặc lý do không hợp lệ (lý do từ 1 đến 500 ký tự).");
        if (await FindAsync(request.WarehouseId, key, ct) is { } existing)
            return SameRequest(existing, request);

        var ownsTransaction = db.Database.CurrentTransaction == null;
        await using var transaction = ownsTransaction ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            var slip = new StockWriteOff
            {
                WarehouseId = request.WarehouseId, Kind = request.Kind, OrderId = request.OrderId, Reason = request.Reason,
                IdempotencyKey = key, CreatedByUserId = currentUser.UserId, CreatedAt = time.GetUtcNow().UtcDateTime
            };
            db.Add(slip);
            await db.SaveChangesAsync(ct);
            // ⚙️ Trừ theo thứ tự Id (cùng thứ tự khóa dòng tồn với bán hàng); concurrency token của Stock → 409 khi tranh
            foreach (var (variantId, quantity) in request.Lines.OrderBy(x => x.VariantId))
            {
                var unitCost = await inventory.WriteOffAsync(variantId, request.WarehouseId, quantity, slip.Id, request.Reason);
                slip.Lines.Add(new StockWriteOffLine { ProductVariantId = variantId, Quantity = quantity, UnitCost = unitCost });
            }
            slip.TotalCost = StockWriteOffRules.TotalCost(slip.Lines.Select(x => (x.Quantity, x.UnitCost)));
            await db.SaveChangesAsync(ct);
            if (transaction != null)
                await transaction.CommitAsync(ct);
            return (await FindByIdAsync(slip.Id, ct))!;
        }
        catch (DbUpdateException ex) when (transaction != null && DbConstraintErrors.IsUniqueViolation(ex))
        {
            // Hai lần gửi cùng khóa chạy song song: bên sau trả phiếu bên trước đã tạo
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            var winner = await FindAsync(request.WarehouseId, key, ct) ?? throw new ConflictException("Phiếu hủy đang được tạo, vui lòng thử lại.");
            return SameRequest(winner, request);
        }
        catch (DbUpdateConcurrencyException) when (transaction != null)
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            throw new ConflictException("Tồn kho vừa thay đổi, vui lòng thử lại.");
        }
    }

    public async Task<List<StockWriteOffDto>> ListAsync(int warehouseId, DateTime? from, DateTime? to, CancellationToken ct = default)
    {
        if (from != null && to != null && from >= to)
            throw new BadRequestException("Thời gian bắt đầu phải trước thời gian kết thúc.");
        var ids = await db.Set<StockWriteOff>().AsNoTracking()
            .Where(x => x.WarehouseId == warehouseId && (from == null || x.CreatedAt >= from) && (to == null || x.CreatedAt < to))
            .OrderByDescending(x => x.Id).Take(200).Select(x => x.Id).ToListAsync(ct);
        return await LoadAsync(ids, ct);
    }

    private static StockWriteOffDto SameRequest(StockWriteOffDto existing, StockWriteOffRequest request)
    {
        if (existing.Kind != request.Kind || existing.OrderId != request.OrderId || existing.Reason != request.Reason ||
            !existing.Lines.OrderBy(x => x.ProductVariantId).Select(x => (x.ProductVariantId, x.Quantity))
                .SequenceEqual(request.Lines.OrderBy(x => x.VariantId)))
            throw new ConflictException("Khóa idempotency đã dùng cho một phiếu khác.");
        return existing;
    }

    private async Task<StockWriteOffDto?> FindAsync(int warehouseId, string key, CancellationToken ct)
    {
        var id = await db.Set<StockWriteOff>().AsNoTracking().Where(x => x.WarehouseId == warehouseId && x.IdempotencyKey == key)
            .Select(x => (int?)x.Id).SingleOrDefaultAsync(ct);
        return id == null ? null : await FindByIdAsync(id.Value, ct);
    }

    private async Task<StockWriteOffDto?> FindByIdAsync(int id, CancellationToken ct) => (await LoadAsync([id], ct)).SingleOrDefault();

    private async Task<List<StockWriteOffDto>> LoadAsync(List<int> ids, CancellationToken ct)
    {
        var slips = await db.Set<StockWriteOff>().AsNoTracking().Include(x => x.Lines).Where(x => ids.Contains(x.Id)).ToListAsync(ct);
        var variantIds = slips.SelectMany(x => x.Lines).Select(x => x.ProductVariantId).Distinct().ToList();
        var skus = await db.Set<ProductVariants>().AsNoTracking().Where(x => variantIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.SKU, ct);
        return slips.OrderByDescending(x => x.Id).Select(x => new StockWriteOffDto
        {
            StockWriteOffId = x.Id, WarehouseId = x.WarehouseId, Kind = x.Kind, OrderId = x.OrderId, Reason = x.Reason, TotalCost = x.TotalCost,
            CreatedByUserId = x.CreatedByUserId, CreatedAt = x.CreatedAt,
            Lines = x.Lines.OrderBy(l => l.Id).Select(l => new StockWriteOffLineDto
            {
                ProductVariantId = l.ProductVariantId, Sku = skus.GetValueOrDefault(l.ProductVariantId, ""), Quantity = l.Quantity, UnitCost = l.UnitCost
            }).ToList()
        }).ToList();
    }
}
