using ef;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// s15v F&B 1e-2 (design/food-beverage.md FB19-3, FB20, FB21): phiếu mua nhanh / đi chợ — nhập hàng không cần nhà cung cấp, nơi mua tự ghi,
// mỗi dòng ghi số tiền thật đã trả (giá vốn = tiền / số lượng gốc), trả bằng một hay nhiều nguồn tiền. Dùng chung mọi shop.
// User 2026-10-30: phiếu vượt hạn mức vẫn ghi NGAY (tồn + giá vốn + tiền), chỉ chờ Admin duyệt để quy trách nhiệm (không đảo ngược).
public enum QuickPurchaseStatus
{
    Recorded = 0,
    PendingReview = 1,
    Approved = 2,
    NotApproved = 3
}

public enum QuickPurchasePaymentSource
{
    // Két của ca đang mở (phiếu chi PayOut, cần quản lý cửa hàng)
    Drawer = 0,
    // Chuyển khoản / tài khoản công ty (mã giao dịch)
    Transfer = 1,
    // Tiền ngoài của một người → khoản ứng phải hoàn (ExpenseAdvance)
    Advance = 2
}

public class QuickPurchase : Entity
{
    public int WarehouseId { get; set; }
    public string? Place { get; set; }
    public string? Note { get; set; }
    // ⚙️ Bắt buộc, duy nhất theo kho: gửi lại → trả phiếu đã ghi, không cộng tồn / chi két hai lần
    public string IdempotencyKey { get; set; } = null!;
    public string Currency { get; set; } = "VND";
    public decimal TotalAmount { get; set; }
    public QuickPurchaseStatus Status { get; set; }
    // Bản chụp hạn mức lúc lập (Purchasing.QuickPurchaseReviewAmount; 0 = không cần duyệt)
    public decimal ReviewThreshold { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }
    public List<QuickPurchaseLine> Lines { get; set; } = [];
    public List<QuickPurchasePayment> Payments { get; set; } = [];
}

public class QuickPurchaseLine : Entity
{
    public int QuickPurchaseId { get; set; }
    public int ProductVariantId { get; set; }
    // F&B 3a: hạn sử dụng của lô mua nhanh (khi bật lô)
    public DateTime? ExpiresAt { get; set; }
    // Số lượng gốc vào kho
    public int Quantity { get; set; }
    // Bản chụp đơn vị mua (1e-1) khi nhập theo thùng / vỉ; null = đơn vị gốc
    public int? PurchaseUnitId { get; set; }
    public string? PurchaseUnitName { get; set; }
    public int? PurchaseUnitFactor { get; set; }
    public int? PurchaseQty { get; set; }
    // Tiền thật đã trả cho dòng; giá vốn đơn vị = Amount / Quantity (4 số lẻ)
    public decimal Amount { get; set; }
    public decimal UnitCost { get; set; }
}

public class QuickPurchasePayment : Entity
{
    public int QuickPurchaseId { get; set; }
    public QuickPurchasePaymentSource Source { get; set; }
    public decimal Amount { get; set; }
    public int? ShiftId { get; set; }
    public int? CashMovementId { get; set; }
    public string? Reference { get; set; }
    public int? AdvancerUserId { get; set; }
    public string? AdvancerName { get; set; }
}

public class QuickPurchaseConfiguration : IEntityTypeConfiguration<QuickPurchase>, IEntityTypeConfiguration<QuickPurchaseLine>, IEntityTypeConfiguration<QuickPurchasePayment>
{
    public void Configure(EntityTypeBuilder<QuickPurchase> builder)
    {
        builder.ToTable("QuickPurchases");
        builder.Property(x => x.Place).HasMaxLength(QuickPurchaseRules.MaxPlaceLength);
        builder.Property(x => x.Note).HasMaxLength(QuickPurchaseRules.MaxNoteLength);
        builder.Property(x => x.ReviewNote).HasMaxLength(QuickPurchaseRules.MaxNoteLength);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(QuickPurchaseRules.MaxKeyLength).IsRequired();
        builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.TotalAmount).HasPrecision(18, 2);
        builder.Property(x => x.ReviewThreshold).HasPrecision(18, 2);
        builder.HasIndex(x => new { x.WarehouseId, x.IdempotencyKey }).IsUnique();
        builder.HasIndex(x => new { x.WarehouseId, x.CreatedAt });
        builder.HasIndex(x => new { x.Status, x.CreatedAt });
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.QuickPurchaseId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Payments).WithOne().HasForeignKey(x => x.QuickPurchaseId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<QuickPurchaseLine> builder)
    {
        builder.ToTable("QuickPurchaseLines");
        builder.Property(x => x.PurchaseUnitName).HasMaxLength(PurchaseUnitRules.MaxNameLength);
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.UnitCost).HasPrecision(18, 4);
        builder.HasIndex(x => new { x.QuickPurchaseId, x.ProductVariantId }).IsUnique();
        builder.HasOne<ProductVariants>().WithMany().HasForeignKey(x => x.ProductVariantId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<QuickPurchasePayment> builder)
    {
        builder.ToTable("QuickPurchasePayments");
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Reference).HasMaxLength(QuickPurchaseRules.MaxReferenceLength);
        builder.Property(x => x.AdvancerName).HasMaxLength(QuickPurchaseRules.MaxAdvancerNameLength);
        builder.HasIndex(x => x.CashMovementId);
    }
}

// Sự kiện → thông báo (QuickPurchaseNotificationRule): phiếu vượt hạn mức chờ duyệt (Admin), Admin đã quyết định (người lập)
public sealed record QuickPurchaseReviewRequested(int QuickPurchaseId) : DomainEvent;
public sealed record QuickPurchaseReviewed(int QuickPurchaseId) : DomainEvent;

public static class QuickPurchaseRules
{
    public const int MaxLines = 100;
    public const int MaxPayments = 10;
    public const int MaxPlaceLength = 200;
    public const int MaxNoteLength = 500;
    public const int MaxKeyLength = 100;
    public const int MaxReferenceLength = 100;
    public const int MaxAdvancerNameLength = 100;

    public static string Code(int id) => $"MN-{id:D6}";

    // Tiền đúng đơn vị của tiền tệ (VND không số lẻ); không âm (dương khi bắt buộc)
    public static void EnsureMoney(decimal amount, string currency, string field, bool allowZero)
    {
        if (amount < 0 || (!allowZero && amount == 0))
            throw new BadRequestException(allowZero ? $"{field} không được âm." : $"{field} phải lớn hơn 0.");
        if (CurrencyPrecision.Round(amount, currency) != amount)
            throw new BadRequestException($"{field} không đúng đơn vị tiền {currency}.");
    }

    // null = hợp lệ: 1–100 dòng, mỗi hàng một dòng
    public static string? ValidateLines(IReadOnlyList<int> variantIds)
    {
        if (variantIds.Count == 0)
            return "Phiếu mua nhanh cần ít nhất một dòng hàng.";
        if (variantIds.Count > MaxLines)
            return $"Phiếu mua nhanh tối đa {MaxLines} dòng.";
        return variantIds.Distinct().Count() != variantIds.Count ? "Mỗi hàng chỉ một dòng trong phiếu (gộp số lượng)." : null;
    }

    // ⚙️ Tổng các nguồn tiền = tổng phiếu; mỗi nguồn đủ thông tin của nó. Không có tiền thì không có nguồn.
    public static void ValidatePayments(decimal total, IReadOnlyList<QuickPurchasePaymentInputDto> payments, string currency)
    {
        if (payments.Count > MaxPayments)
            throw new BadRequestException($"Tối đa {MaxPayments} lần trả mỗi phiếu.");
        if (total == 0 && payments.Count > 0)
            throw new BadRequestException("Phiếu không có tiền thì không ghi nguồn tiền.");
        if (total > 0 && payments.Count == 0)
            throw new BadRequestException("Cần ghi nguồn tiền đã trả (két, chuyển khoản hoặc tiền ứng).");
        foreach (var payment in payments)
        {
            if (!Enum.IsDefined(payment.Source))
                throw new BadRequestException("Nguồn tiền không hợp lệ.");
            EnsureMoney(payment.Amount, currency, "Số tiền mỗi lần trả", allowZero: false);
            var hasAdvancer = payment.AdvancerUserId != null || !string.IsNullOrWhiteSpace(payment.AdvancerName);
            switch (payment.Source)
            {
                case QuickPurchasePaymentSource.Drawer when payment.ShiftId == null || hasAdvancer:
                    throw new BadRequestException("Chi từ két cần ca đang mở (shiftId), không ghi người ứng.");
                case QuickPurchasePaymentSource.Transfer when string.IsNullOrWhiteSpace(payment.Reference) || payment.ShiftId != null || hasAdvancer:
                    throw new BadRequestException("Chuyển khoản cần mã giao dịch, không ghi ca / người ứng.");
                case QuickPurchasePaymentSource.Advance when payment.ShiftId != null ||
                     (payment.AdvancerUserId == null) == string.IsNullOrWhiteSpace(payment.AdvancerName):
                    throw new BadRequestException("Tiền ứng cần đúng một người ứng: tài khoản nhân viên hoặc tên (chỉ Admin).");
            }
            if (payment.Reference?.Trim().Length > MaxReferenceLength || payment.AdvancerName?.Trim().Length > MaxAdvancerNameLength)
                throw new BadRequestException($"Mã giao dịch / tên người ứng tối đa {MaxReferenceLength} ký tự.");
        }
        if (payments.Sum(x => x.Amount) != total)
            throw new BadRequestException("Tổng các lần trả phải bằng tổng tiền phiếu.");
    }

    public static decimal UnitCost(decimal amount, int quantity) =>
        Math.Round(amount / quantity, InventoryCostRules.CostDecimals, MidpointRounding.AwayFromZero);

    // FB21: vượt hạn mức → vẫn ghi, chờ Admin duyệt; 0 = không cần duyệt
    public static QuickPurchaseStatus StatusOnCreate(decimal total, decimal threshold) =>
        threshold > 0 && total > threshold ? QuickPurchaseStatus.PendingReview : QuickPurchaseStatus.Recorded;
}
