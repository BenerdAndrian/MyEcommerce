using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// E5 (user 2026-10-27): hóa đơn điều chỉnh / thay thế lập TỰ ĐỘNG qua adapter nhà cung cấp; thất bại → chuyển xử lý tay
// có theo dõi (trạng thái ManualRequired, danh sách việc của kế toán) và nhắc định kỳ tới khi kế toán ghi kết quả.
public enum SalesInvoiceAdjustmentKind
{
    // Điều chỉnh giảm theo khoản hoàn tiền (trả hàng / hủy sau khi phát hành)
    Adjustment = 0,
    // Thay thế hóa đơn lập sai (người mua / thông tin) — kế toán yêu cầu
    Replacement = 1
}

public enum SalesInvoiceAdjustmentStatus
{
    // Chờ phát hành (hóa đơn gốc phải đã phát hành)
    Pending = 0,
    Issuing = 1,
    Issued = 2,
    // Lỗi tạm thời, chờ thử lại có backoff
    Failed = 3,
    // API thất bại hẳn / nhà cung cấp không hỗ trợ → kế toán làm trên cổng nhà cung cấp, được nhắc tới khi ghi kết quả
    ManualRequired = 4,
    // Kế toán đã làm tay và ghi số hóa đơn
    ManualDone = 5
}

public class SalesInvoiceAdjustment : Entity
{
    public int SalesInvoiceId { get; set; }
    public SalesInvoiceAdjustmentKind Kind { get; set; }
    // Khoản hoàn gây ra điều chỉnh (null với thay thế); unique theo hóa đơn → sự kiện tới 2 lần không lập 2 điều chỉnh
    public int? RefundId { get; set; }
    // Mã tham chiếu gửi nhà cung cấp (idempotency key), duy nhất
    public string Reference { get; set; } = null!;
    public string Reason { get; set; } = null!;
    public SalesInvoiceAdjustmentStatus Status { get; set; }

    // Số tiền (âm = giảm) + dòng điều chỉnh (SalesInvoiceLine, tiền có dấu) — snapshot lúc tạo
    public decimal TotalAmount { get; set; }
    public decimal AmountBeforeTax { get; set; }
    public decimal TaxAmount { get; set; }
    public string LinesJson { get; set; } = null!;

    public int Attempts { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    public DateTime? LockedUntil { get; set; }
    public string? LastError { get; set; }

    public string? ProviderCode { get; set; }
    public string? InvoiceNo { get; set; }
    public string? Series { get; set; }
    public string? LookupCode { get; set; }
    public DateTime? IssuedAt { get; set; }

    // Xử lý tay có theo dõi
    public DateTime? ManualRequiredAt { get; set; }
    public DateTime? LastRemindedAt { get; set; }
    public int ReminderCount { get; set; }
    public DateTime? ManualResolvedAt { get; set; }
    public int? ManualResolvedByUserId { get; set; }
    public string? ManualNote { get; set; }

    // Người mua của chứng từ (điều chỉnh: chép từ hóa đơn gốc; thay thế: thông tin đã sửa)
    public InvoiceBuyerType BuyerType { get; set; }
    public string BuyerName { get; set; } = null!;
    public string? BuyerTaxCode { get; set; }
    public string? BuyerAddress { get; set; }
    public string? BuyerEmail { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class SalesInvoiceAdjustmentConfiguration : IEntityTypeConfiguration<SalesInvoiceAdjustment>
{
    public void Configure(EntityTypeBuilder<SalesInvoiceAdjustment> builder)
    {
        builder.ToTable("SalesInvoiceAdjustments");
        builder.Property(x => x.Reference).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        builder.Property(x => x.LastError).HasMaxLength(500);
        builder.Property(x => x.ManualNote).HasMaxLength(500);
        builder.Property(x => x.ProviderCode).HasMaxLength(30);
        builder.Property(x => x.InvoiceNo).HasMaxLength(50);
        builder.Property(x => x.Series).HasMaxLength(20);
        builder.Property(x => x.LookupCode).HasMaxLength(100);
        builder.Property(x => x.BuyerName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.BuyerTaxCode).HasMaxLength(20);
        builder.Property(x => x.BuyerAddress).HasMaxLength(500);
        builder.Property(x => x.BuyerEmail).HasMaxLength(200);
        foreach (var money in new[] { nameof(SalesInvoiceAdjustment.TotalAmount), nameof(SalesInvoiceAdjustment.AmountBeforeTax), nameof(SalesInvoiceAdjustment.TaxAmount) })
            builder.Property(money).HasPrecision(18, 2);
        builder.HasIndex(x => x.Reference).IsUnique();
        builder.HasIndex(x => new { x.SalesInvoiceId, x.RefundId }).IsUnique().HasFilter("[RefundId] IS NOT NULL");
        builder.HasIndex(x => new { x.Status, x.NextAttemptAt });
        builder.HasOne<SalesInvoice>().WithMany().HasForeignKey(x => x.SalesInvoiceId).OnDelete(DeleteBehavior.Restrict);
    }
}
