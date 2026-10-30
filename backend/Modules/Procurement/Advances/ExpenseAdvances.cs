using ef;
using es;
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// s15v F&B 1e-2 / 1e-3, FB20 (design/food-beverage.md §7): khoản ứng = nghĩa vụ hoàn lại cho người bỏ tiền ngoài ra trả một phiếu mua nhanh.
// 1e-2 tạo khoản (Open). 1e-3: sổ hoàn ứng append-only (FB20b) — mỗi lần hoàn (két / chuyển khoản), chuyển phần còn lại thành vốn góp (FB20c)
// hoặc dòng đảo (sai sót) là MỘT dòng, không sửa / xóa dòng đã ghi; số đã hoàn / vốn góp / trạng thái tính lại từ sổ (ExpenseAdvanceRules).
public enum ExpenseAdvanceStatus
{
    Open = 0,
    PartiallyReimbursed = 1,
    Reimbursed = 2,
    ConvertedToCapital = 3
}

public class ExpenseAdvance : Entity
{
    public int WarehouseId { get; set; }
    public int QuickPurchaseId { get; set; }
    // Một lần trả "tiền ứng" của phiếu = một khoản ứng
    public int QuickPurchasePaymentId { get; set; }
    // FB20a: nhân viên có tài khoản (tra / báo được) hoặc tên tự do (chỉ Admin ghi, vd. chủ shop)
    public int? AdvancerUserId { get; set; }
    public string? AdvancerName { get; set; }
    public string Currency { get; set; } = "VND";
    public decimal Amount { get; set; }
    // Tính lại từ sổ sau mỗi dòng (lưu sẵn để lọc / báo cáo không cần cộng sổ)
    public decimal ReimbursedAmount { get; set; }
    public decimal CapitalAmount { get; set; }
    public ExpenseAdvanceStatus Status { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    // FB20d-3: lần nhắc quá hạn gần nhất (worker nhắc lại sau mỗi N ngày)
    public DateTime? LastRemindedAt { get; set; }
    // ⚙️ Tăng ở mọi dòng sổ: hai lần hoàn cùng lúc → bên sau 409, không hoàn quá số còn nợ
    [ConcurrencyCheck]
    public int Version { get; set; }
    public List<ExpenseAdvanceEntry> Entries { get; set; } = [];
}

public enum ExpenseAdvanceEntryKind
{
    Reimbursement = 0,
    CapitalConversion = 1,
    // Đảo một dòng đã ghi (sai sót), có lý do; số tiền = số của dòng bị đảo
    Reversal = 2
}

public enum ExpenseAdvanceReimbursementMethod
{
    // Chi từ két ca đang mở (quản lý cửa hàng; phiếu chi PayOut liên kết)
    Drawer = 0,
    // Chuyển khoản (Admin; mã giao dịch)
    Transfer = 1
}

public class ExpenseAdvanceEntry : Entity
{
    public int ExpenseAdvanceId { get; set; }
    public ExpenseAdvanceEntryKind Kind { get; set; }
    public decimal Amount { get; set; }
    public ExpenseAdvanceReimbursementMethod? Method { get; set; }
    public int? ShiftId { get; set; }
    public int? CashMovementId { get; set; }
    public string? Reference { get; set; }
    public string? Note { get; set; }
    // Dòng bị đảo (unique: mỗi dòng đảo tối đa một lần)
    public int? ReversesEntryId { get; set; }
    // ⚙️ Bắt buộc, unique theo khoản ứng: bấm lại → trả dòng đã ghi
    public string IdempotencyKey { get; set; } = null!;
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class ExpenseAdvanceConfiguration : IEntityTypeConfiguration<ExpenseAdvance>, IEntityTypeConfiguration<ExpenseAdvanceEntry>
{
    public void Configure(EntityTypeBuilder<ExpenseAdvance> builder)
    {
        builder.ToTable("ExpenseAdvances");
        builder.Property(x => x.AdvancerName).HasMaxLength(QuickPurchaseRules.MaxAdvancerNameLength);
        builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.ReimbursedAmount).HasPrecision(18, 2);
        builder.Property(x => x.CapitalAmount).HasPrecision(18, 2);
        builder.HasIndex(x => x.QuickPurchasePaymentId).IsUnique();
        builder.HasIndex(x => new { x.Status, x.CreatedAt });
        builder.HasIndex(x => x.AdvancerUserId);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<QuickPurchase>().WithMany().HasForeignKey(x => x.QuickPurchaseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<QuickPurchasePayment>().WithMany().HasForeignKey(x => x.QuickPurchasePaymentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.AdvancerUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Entries).WithOne().HasForeignKey(x => x.ExpenseAdvanceId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ExpenseAdvanceEntry> builder)
    {
        builder.ToTable("ExpenseAdvanceEntries");
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Reference).HasMaxLength(QuickPurchaseRules.MaxReferenceLength);
        builder.Property(x => x.Note).HasMaxLength(QuickPurchaseRules.MaxNoteLength);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(QuickPurchaseRules.MaxKeyLength).IsRequired();
        builder.HasIndex(x => new { x.ExpenseAdvanceId, x.IdempotencyKey }).IsUnique();
        builder.HasIndex(x => x.ReversesEntryId).IsUnique().HasFilter("[ReversesEntryId] IS NOT NULL");
        builder.HasIndex(x => x.CashMovementId);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

// Sự kiện → thông báo: người ứng được hoàn / dòng bị đảo; khoản ứng quá hạn (worker)
public sealed record ExpenseAdvanceEntryRecorded(int ExpenseAdvanceId, int EntryId) : DomainEvent;
public sealed record ExpenseAdvancesOverdue(int WarehouseId, IReadOnlyList<int> ExpenseAdvanceIds) : DomainEvent;

// Luật thuần của sổ hoàn ứng (một chỗ cho mọi dòng, báo cáo, worker)
public static class ExpenseAdvanceRules
{
    public sealed record Balance(decimal Reimbursed, decimal Capital, decimal Outstanding, ExpenseAdvanceStatus Status);

    // Số đã hoàn / vốn góp = Σ dòng loại đó − Σ dòng đảo của chúng; còn nợ = tiền ứng − hai số trên
    public static Balance Compute(decimal amount, IReadOnlyCollection<ExpenseAdvanceEntry> entries)
    {
        var reversed = entries.Where(x => x.Kind == ExpenseAdvanceEntryKind.Reversal && x.ReversesEntryId != null).Select(x => x.ReversesEntryId!.Value).ToHashSet();
        decimal Sum(ExpenseAdvanceEntryKind kind) => entries.Where(x => x.Kind == kind && !reversed.Contains(x.Id)).Sum(x => x.Amount);
        var reimbursed = Sum(ExpenseAdvanceEntryKind.Reimbursement);
        var capital = Sum(ExpenseAdvanceEntryKind.CapitalConversion);
        var outstanding = amount - reimbursed - capital;
        var status = outstanding > 0
            ? reimbursed > 0 ? ExpenseAdvanceStatus.PartiallyReimbursed : ExpenseAdvanceStatus.Open
            : capital > 0 ? ExpenseAdvanceStatus.ConvertedToCapital : ExpenseAdvanceStatus.Reimbursed;
        return new Balance(reimbursed, capital, outstanding, status);
    }

    // Hoàn không vượt số còn nợ; tiền đúng đơn vị tiền tệ
    public static void EnsureReimbursable(decimal amount, decimal outstanding, string currency)
    {
        QuickPurchaseRules.EnsureMoney(amount, currency, "Số tiền hoàn ứng", allowZero: false);
        if (outstanding <= 0)
            throw new ConflictException("Khoản ứng đã hoàn xong hoặc đã chuyển thành vốn góp.");
        if (amount > outstanding)
            throw new BadRequestException($"Số tiền hoàn vượt số còn nợ ({outstanding:N0}).");
    }

    // FB20d-3: còn nợ và đã quá N ngày kể từ khi ứng; nhắc lại mỗi N ngày. N = 0 → không nhắc
    public static bool IsOverdue(DateTime createdAt, decimal outstanding, int days, DateTime now) =>
        days > 0 && outstanding > 0 && createdAt.AddDays(days) <= now;

    public static bool DueForReminder(DateTime createdAt, DateTime? lastRemindedAt, decimal outstanding, int days, DateTime now) =>
        IsOverdue(createdAt, outstanding, days, now) && (lastRemindedAt == null || lastRemindedAt.Value.AddDays(days) <= now);
}

public class ReimburseExpenseAdvanceDto
{
    [Required, StringLength(QuickPurchaseRules.MaxKeyLength)] public string IdempotencyKey { get; set; } = "";
    [Range(typeof(decimal), "0", "9999999999999999.99")] public decimal Amount { get; set; }
    public ExpenseAdvanceReimbursementMethod Method { get; set; }
    // Drawer: ca đang mở của cửa hàng bán từ kho của khoản ứng
    public int? ShiftId { get; set; }
    // Transfer: mã giao dịch
    [StringLength(QuickPurchaseRules.MaxReferenceLength)] public string? Reference { get; set; }
    [StringLength(QuickPurchaseRules.MaxNoteLength)] public string? Note { get; set; }
}

// Chuyển phần còn lại thành vốn góp / đảo một dòng: lý do bắt buộc
public class ExpenseAdvanceDecisionDto
{
    [Required, StringLength(QuickPurchaseRules.MaxKeyLength)] public string IdempotencyKey { get; set; } = "";
    [Required, StringLength(QuickPurchaseRules.MaxNoteLength)] public string Reason { get; set; } = "";
}

public class ExpenseAdvanceQueryDto
{
    public int? WarehouseId { get; set; }
    public int? AdvancerUserId { get; set; }
    public ExpenseAdvanceStatus? Status { get; set; }
    // Chỉ khoản còn nợ / chỉ khoản quá hạn (Purchasing.AdvanceReminderDays)
    public bool OutstandingOnly { get; set; }
    public bool OverdueOnly { get; set; }
    [Range(1, int.MaxValue)] public int Page { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 20;
}

public class ExpenseAdvanceEntryDto
{
    public int EntryId { get; set; }
    public ExpenseAdvanceEntryKind Kind { get; set; }
    public decimal Amount { get; set; }
    public ExpenseAdvanceReimbursementMethod? Method { get; set; }
    public int? ShiftId { get; set; }
    public int? CashMovementId { get; set; }
    public string? Reference { get; set; }
    public string? Note { get; set; }
    public int? ReversesEntryId { get; set; }
    public bool Reversed { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class ExpenseAdvanceDto
{
    public int ExpenseAdvanceId { get; set; }
    public int WarehouseId { get; set; }
    public int QuickPurchaseId { get; set; }
    public string QuickPurchaseCode { get; set; } = "";
    public int? AdvancerUserId { get; set; }
    public string? AdvancerName { get; set; }
    public string Currency { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal ReimbursedAmount { get; set; }
    public decimal CapitalAmount { get; set; }
    public decimal OutstandingAmount { get; set; }
    public ExpenseAdvanceStatus Status { get; set; }
    public int AgeDays { get; set; }
    public bool Overdue { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<ExpenseAdvanceEntryDto> Entries { get; set; } = [];
}

// FB20d-2: vốn bỏ ra nhập hàng (phiếu mua nhanh lập trong kỳ) theo nguồn tiền; phần tiền ứng chia theo tình trạng hiện tại
public class PurchaseFundingReportDto
{
    public DateTime From { get; set; }
    public DateTime To { get; set; }
    public int? WarehouseId { get; set; }
    public string Currency { get; set; } = "";
    public int SlipCount { get; set; }
    public decimal TotalSpent { get; set; }
    public decimal FromDrawer { get; set; }
    public decimal ByTransfer { get; set; }
    public decimal Advanced { get; set; }
    public decimal AdvanceReimbursedFromDrawer { get; set; }
    public decimal AdvanceReimbursedByTransfer { get; set; }
    public decimal AdvanceConvertedToCapital { get; set; }
    public decimal AdvanceOutstanding { get; set; }
}
