using ef;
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
    // 3c (KK7): phiếu kiểm kê cuối ca của ca bán này (ca POS — module tùy chọn, không FK); null = phiếu thường
    public int? ShiftId { get; set; }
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
    // 3c: phiếu mới hơn đã đếm lại hàng này khi phiếu này còn chờ duyệt → dòng này không ghi sổ (tránh ghi chênh lệch hai lần)
    public int? SupersededByStocktakeId { get; set; }
    // 3b-2: hàng theo hạn đếm theo lô → số đếm dòng = Σ lô; duyệt ghi chênh lệch đúng từng lô
    public List<StocktakeLotCount> Lots { get; set; } = [];
    // ⚙️ true khi phiếu đang Counting / Submitted → unique lọc (WarehouseId, ProductVariantId): hai phiếu mở không đếm trùng một hàng
    // (nếu không, duyệt cả hai sẽ ghi chênh lệch hai lần)
    public bool IsOpen { get; set; } = true;
}

// 3b-2 (KK1 "theo lô nếu theo hạn"): số đếm một lô. StockLotId = lô đang có (module lô, không FK); null = lô mới tìm thấy (cần hạn)
public class StocktakeLotCount : Entity
{
    public int StocktakeLineId { get; set; }
    public int? StockLotId { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public int CountedQuantity { get; set; }
    // Còn lại của lô lúc đếm (0 với lô mới)
    public int BookQuantity { get; set; }
}

// 3c (KK7): hàng "đếm mỗi ca" (theo sản phẩm; mọi variant có tồn riêng). Bảng riêng của kiểm kê, danh mục lõi không đổi.
public class StocktakeShiftProduct : Entity
{
    public int ProductId { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class StocktakeConfiguration : IEntityTypeConfiguration<Stocktake>, IEntityTypeConfiguration<StocktakeLine>, IEntityTypeConfiguration<StocktakeShiftProduct>,
    IEntityTypeConfiguration<StocktakeLotCount>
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
        b.HasIndex(x => x.ShiftId);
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
        b.HasMany(x => x.Lots).WithOne().HasForeignKey(x => x.StocktakeLineId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<StocktakeLotCount> b)
    {
        b.ToTable("StocktakeLotCounts");
        b.HasIndex(x => x.StocktakeLineId);
    }

    public void Configure(EntityTypeBuilder<StocktakeShiftProduct> b)
    {
        b.ToTable("StocktakeShiftProducts");
        b.HasIndex(x => x.ProductId).IsUnique();
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
    }
}

// 3c: điểm mở rộng "ca bán" cho phiếu cuối ca. Lõi không biết POS; module POS thay NoStocktakeShifts.
// ResolveAsync: 404 không có ca, 403 người đang đăng nhập không bán được ở cửa hàng của ca → (ca, kho của cửa hàng, ca còn mở?)
public sealed record StocktakeShift(int ShiftId, int WarehouseId, bool IsOpen);

public interface IStocktakeShiftScope
{
    Task<StocktakeShift> ResolveAsync(int shiftId, CancellationToken ct = default);
}

public sealed class NoStocktakeShifts : IStocktakeShiftScope
{
    public Task<StocktakeShift> ResolveAsync(int shiftId, CancellationToken ct = default) =>
        throw new BadRequestException("Shop chưa dùng ca bán (POS): không lập được phiếu kiểm kê cuối ca.");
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
    // 3c: danh sách "đếm mỗi ca"; ShiftId = phiếu cuối ca của ca này (thu ngân của ca lập / đếm / nộp được; kho lấy theo ca nếu WarehouseId = 0)
    public bool ShiftList { get; set; }
    public int? ShiftId { get; set; }
    public string? Note { get; set; }
    public string IdempotencyKey { get; set; } = "";
}

public class StocktakeCountDto
{
    public int ProductVariantId { get; set; }
    // Có Lots (hàng theo hạn) → số đếm dòng = Σ lô, giá trị này bỏ qua
    public int CountedQuantity { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public List<StocktakeLotCountInputDto>? Lots { get; set; }
}

public class StocktakeLotCountInputDto
{
    // Lô đang có (từ countableLots); null = lô mới tìm thấy → cần ExpiresAt
    public int? StockLotId { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public int CountedQuantity { get; set; }
}

public class StocktakeLotCountDto
{
    public int? StockLotId { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public int CountedQuantity { get; set; }
    // Đếm mù: null khi phiếu đang đếm
    public int? BookQuantity { get; set; }
    public int? Variance { get; set; }
}

// Lô để chọn khi đếm (chỉ hạn, không lộ số sổ)
public class StocktakeCountableLotDto
{
    public int StockLotId { get; set; }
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
    public int? SupersededByStocktakeId { get; set; }
    public List<StocktakeLotCountDto> Lots { get; set; } = [];
    // Chỉ khi phiếu đang đếm và hàng theo lô
    public List<StocktakeCountableLotDto> CountableLots { get; set; } = [];
}

public class StocktakeShiftProductDto
{
    public int ProductId { get; set; }
    public bool CountEveryShift { get; set; }
}

// Ca này có phải nộp phiếu cuối ca không, đã nộp chưa (màn hình đóng ca)
public class StocktakeShiftStatusDto
{
    public int ShiftId { get; set; }
    public bool Required { get; set; }
    public bool Done { get; set; }
    public int? StocktakeId { get; set; }
    public StocktakeStatus? Status { get; set; }
    public List<string> MissingSkus { get; set; } = [];
}

public class StocktakeDto
{
    public int StocktakeId { get; set; }
    public string Code { get; set; } = "";
    public int WarehouseId { get; set; }
    public StocktakeStatus Status { get; set; }
    public int? ShiftId { get; set; }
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
    public const int MaxLotsPerLine = 100;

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
        if (lines.Any(x => x.ProductVariantId <= 0 || x.CountedQuantity < 0 || x.CountedQuantity > MaxQuantity))
            return "Mã hàng phải hợp lệ và số đếm không được âm.";
        foreach (var lots in lines.Where(x => x.Lots != null).Select(x => x.Lots!))
        {
            if (lots.Count == 0 || lots.Count > MaxLotsPerLine)
                return $"Đếm theo lô: 1–{MaxLotsPerLine} lô mỗi hàng.";
            if (lots.Any(x => x.CountedQuantity < 0 || x.CountedQuantity > MaxQuantity))
                return "Số đếm của lô không được âm.";
            if (lots.Where(x => x.StockLotId != null).GroupBy(x => x.StockLotId).Any(g => g.Count() > 1))
                return "Mỗi lô chỉ một dòng số đếm.";
            if (lots.Any(x => x.StockLotId == null && x.ExpiresAt == null))
                return "Lô mới tìm thấy khi kiểm kê cần hạn sử dụng.";
            if ((long)lots.Sum(x => (long)x.CountedQuantity) > MaxQuantity)
                return "Tổng số đếm quá lớn.";
        }
        return null;
    }

    // 3b-2: chênh lệch từng lô (đếm − sổ lúc đếm) gửi cho ledger lô
    public static List<StockLotTarget> LotTargets(IEnumerable<StocktakeLotCount> lots) =>
        lots.Select(x => new StockLotTarget(x.StockLotId, x.ExpiresAt, x.CountedQuantity - x.BookQuantity)).ToList();

    public static DateTime? Utc(DateTime? value) => value is not { } v ? null
        : v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : DateTime.SpecifyKind(v, DateTimeKind.Utc);
}
