using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// s15v F&B 3b (design/food-step3.md KK1–KK6, KK8; user duyệt 2026-10-31): phiếu kiểm kê theo kho — dùng cho mọi shop, KHÔNG cần module lô.
// Lập phiếu (danh sách hàng / nhóm / mọi hàng có tồn) → nhân viên đếm mù (không thấy sổ) → nộp → quản lý kho / cửa hàng duyệt
// (chênh lệch giá trị vượt ngưỡng → chỉ Admin) → ghi thiếu / thừa vào sổ kho theo giá vốn bình quân. Phiếu đã duyệt không sửa (KK8).
public enum StocktakeStatus
{
    Counting = 0,     // đang đếm (đếm mù)
    Submitted = 1,    // đã nộp, chờ duyệt — người duyệt thấy sổ + chênh lệch
    Approved = 2,     // đã duyệt + ghi sổ kho
    Rejected = 3,     // không duyệt (không ghi sổ) → đếm lại bằng phiếu mới
    Cancelled = 4     // hủy khi đang đếm
}

public class Stocktake : Entity
{
    public int WarehouseId { get; set; }
    public StocktakeStatus Status { get; set; }
    public string? Note { get; set; }
    // ⚙️ Idempotency lập phiếu: gửi lại cùng khóa → trả phiếu đã có
    public string IdempotencyKey { get; set; } = null!;
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? SubmittedByUserId { get; set; }
    public DateTime? SubmittedAt { get; set; }
    // Snapshot lúc nộp (KK4): tổng |chênh lệch| × giá vốn, ngưỡng Admin duyệt lúc đó, có cần Admin không
    public decimal VarianceValue { get; set; }
    public decimal ApprovalThreshold { get; set; }
    public bool RequiresAdmin { get; set; }
    public int? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }
    // Giá trị đã ghi sổ lúc duyệt (giá vốn bình quân lúc ghi): hao hụt / thừa
    public decimal LossValue { get; set; }
    public decimal GainValue { get; set; }
    // ⚙️ Concurrency token: nhập số đếm / nộp / duyệt cùng lúc → bên sau 409, không ghi số đếm vào phiếu đã nộp
    public int Version { get; set; }
    public List<StocktakeLine> Lines { get; set; } = [];
}

public class StocktakeLine : Entity
{
    public int StocktakeId { get; set; }
    // Lặp kho của phiếu để unique "một hàng chỉ trong một phiếu đang mở / kho"
    public int WarehouseId { get; set; }
    public int ProductVariantId { get; set; }
    // null = chưa đếm (nộp phiếu thì bỏ qua dòng này, không điều chỉnh)
    public int? CountedQuantity { get; set; }
    // KK3: tồn sổ chụp lúc nhập số đếm dòng này (không khóa kho; bán sau đó vẫn tính đúng vì chỉ ghi chênh lệch)
    public int? BookQuantity { get; set; }
    public DateTime? CountedAt { get; set; }
    public int? CountedByUserId { get; set; }
    // Hạn của hàng thừa (hàng theo hạn): người đếm ghi hoặc người duyệt nhập lúc duyệt
    public DateTime? ExpiresAt { get; set; }
    // Giá vốn bình quân: lúc nộp (tính ngưỡng) rồi lúc ghi sổ (giá thật đã ghi)
    public decimal? UnitCost { get; set; }
    // Chênh lệch đã ghi sổ (âm = thiếu); null = chưa ghi / không lệch
    public int? PostedDelta { get; set; }
    // ⚙️ true khi phiếu đang Counting / Submitted → unique lọc (WarehouseId, ProductVariantId): hai phiếu mở không đếm trùng một hàng
    // (nếu không, duyệt cả hai sẽ ghi chênh lệch hai lần)
    public bool IsOpen { get; set; } = true;
}

public class StocktakeConfiguration : IEntityTypeConfiguration<Stocktake>, IEntityTypeConfiguration<StocktakeLine>
{
    public void Configure(EntityTypeBuilder<Stocktake> b)
    {
        b.ToTable("Stocktakes");
        b.Property(x => x.Note).HasMaxLength(500);
        b.Property(x => x.ReviewNote).HasMaxLength(500);
        b.Property(x => x.IdempotencyKey).HasMaxLength(100).IsRequired();
        b.Property(x => x.VarianceValue).HasPrecision(18, 4);
        b.Property(x => x.ApprovalThreshold).HasPrecision(18, 4);
        b.Property(x => x.LossValue).HasPrecision(18, 4);
        b.Property(x => x.GainValue).HasPrecision(18, 4);
        b.Property(x => x.Version).IsConcurrencyToken();
        b.HasIndex(x => new { x.WarehouseId, x.IdempotencyKey }).IsUnique();
        b.HasIndex(x => new { x.WarehouseId, x.Status, x.Id });
        b.HasOne<Warehouse>().WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.StocktakeId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<StocktakeLine> b)
    {
        b.ToTable("StocktakeLines");
        b.Property(x => x.UnitCost).HasPrecision(18, 4);
        b.HasIndex(x => new { x.StocktakeId, x.ProductVariantId }).IsUnique();
        b.HasIndex(x => new { x.WarehouseId, x.ProductVariantId }).IsUnique().HasFilter("[IsOpen] = 1");
        b.HasOne<ProductVariants>().WithMany().HasForeignKey(x => x.ProductVariantId).OnDelete(DeleteBehavior.Restrict);
    }
}

// Sự kiện → thông báo (StocktakeNotificationRule): đã nộp chờ duyệt / đã duyệt hoặc không duyệt
public sealed record StocktakeSubmitted(int StocktakeId) : DomainEvent;
public sealed record StocktakeReviewed(int StocktakeId) : DomainEvent;

public class CreateStocktakeDto
{
    public int WarehouseId { get; set; }
    // Chọn hàng (KK1): danh sách variant, hoặc một nhóm (CategoryId), hoặc mọi hàng đang có tồn ở kho (AllStocked)
    public List<int>? ProductVariantIds { get; set; }
    public int? CategoryId { get; set; }
    public bool AllStocked { get; set; }
    public string? Note { get; set; }
    public string IdempotencyKey { get; set; } = "";
}

public class StocktakeCountDto
{
    public int ProductVariantId { get; set; }
    public int CountedQuantity { get; set; }
    public DateTime? ExpiresAt { get; set; }
}

public class RecordStocktakeCountsDto
{
    public List<StocktakeCountDto> Lines { get; set; } = [];
}

public class StocktakeSurplusExpiryDto
{
    public int ProductVariantId { get; set; }
    public DateTime ExpiresAt { get; set; }
}

public class ApproveStocktakeDto
{
    // Hạn cho dòng thừa của hàng theo hạn khi người đếm chưa ghi
    public List<StocktakeSurplusExpiryDto>? SurplusExpiries { get; set; }
    public string? Note { get; set; }
}

public class RejectStocktakeDto
{
    public string Note { get; set; } = "";
}

public class StocktakeLineDto
{
    public int ProductVariantId { get; set; }
    public string Sku { get; set; } = "";
    public string ProductName { get; set; } = "";
    public bool TracksExpiry { get; set; }
    public int? CountedQuantity { get; set; }
    public DateTime? CountedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    // KK2 đếm mù: null khi phiếu đang đếm
    public int? BookQuantity { get; set; }
    public int? Variance { get; set; }
    public decimal? UnitCost { get; set; }
    public decimal? VarianceValue { get; set; }
    public int? PostedDelta { get; set; }
}

public class StocktakeDto
{
    public int StocktakeId { get; set; }
    public string Code { get; set; } = "";
    public int WarehouseId { get; set; }
    public StocktakeStatus Status { get; set; }
    public string? Note { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? SubmittedByUserId { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public decimal? VarianceValue { get; set; }
    public decimal? ApprovalThreshold { get; set; }
    public bool RequiresAdmin { get; set; }
    public int? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }
    public decimal LossValue { get; set; }
    public decimal GainValue { get; set; }
    public int TotalLines { get; set; }
    public int CountedLines { get; set; }
    // Danh sách phiếu không kèm dòng
    public List<StocktakeLineDto> Lines { get; set; } = [];
}

// KK6: hao hụt theo kỳ / kho / hàng — kiểm kê thiếu / thừa đã duyệt + phiếu hủy hàng (1c) cùng chỗ
public class StocktakeVarianceReportRowDto
{
    public int ProductVariantId { get; set; }
    public string Sku { get; set; } = "";
    public string ProductName { get; set; } = "";
    public int LossQuantity { get; set; }
    public decimal LossValue { get; set; }
    public int GainQuantity { get; set; }
    public decimal GainValue { get; set; }
    public int WriteOffQuantity { get; set; }
    public decimal WriteOffValue { get; set; }
    // Hao hụt ròng = thiếu + hủy − thừa
    public decimal NetLossValue { get; set; }
}

// Luật thuần (unit test được)
public static class StocktakeRules
{
    public const int MaxLines = 500;
    public const int MaxKeyLength = 100;
    public const int MaxQuantity = 1_000_000_000;

    public static string Code(int id) => $"KK{id:D6}";

    // null = chưa đếm
    public static int? Variance(int? counted, int? book) => counted is { } c ? c - (book ?? 0) : null;

    // KK4: tổng giá trị chênh lệch tuyệt đối (thiếu và thừa không bù trừ nhau — tránh "thiếu A bù thừa B" lọt ngưỡng)
    public static decimal VarianceValue(IEnumerable<(int? Variance, decimal? UnitCost)> lines) =>
        lines.Sum(x => Math.Abs(x.Variance ?? 0) * (x.UnitCost ?? 0m));

    // 0 = không cần Admin (quản lý kho / cửa hàng duyệt mọi phiếu)
    public static bool RequiresAdmin(decimal varianceValue, decimal threshold) => threshold > 0 && varianceValue > threshold;

    // null = hợp lệ: mỗi hàng một dòng, số đếm 0..MaxQuantity
    public static string? ValidateCounts(IReadOnlyList<StocktakeCountDto> lines)
    {
        if (lines.Count == 0)
            return "Cần ít nhất một dòng số đếm.";
        if (lines.Count > MaxLines)
            return $"Tối đa {MaxLines} dòng mỗi lần.";
        if (lines.GroupBy(x => x.ProductVariantId).Any(g => g.Count() > 1))
            return "Mỗi hàng chỉ một dòng số đếm.";
        return lines.Any(x => x.ProductVariantId <= 0 || x.CountedQuantity < 0 || x.CountedQuantity > MaxQuantity)
            ? "Mã hàng phải hợp lệ và số đếm không được âm." : null;
    }

    public static DateTime? Utc(DateTime? value) => value is not { } v ? null
        : v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : DateTime.SpecifyKind(v, DateTimeKind.Utc);
}
