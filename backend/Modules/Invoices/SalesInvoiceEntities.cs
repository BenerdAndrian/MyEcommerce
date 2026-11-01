using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// P6 (design/procurement.md §7, quyết định user §12.7–12.8): hóa đơn bán hàng điện tử của shop cho khách.
// Hệ thống không tự "tạo" hóa đơn hợp lệ: phát hành qua nhà cung cấp hóa đơn điện tử (IEInvoiceProvider) — họ ký số và
// lấy mã cơ quan thuế. Ở đây chỉ có mô hình, luật thời điểm, phát hành tự động + xử lý ngoại lệ, nhà cung cấp giả (dev).
public enum SalesInvoiceStatus
{
    Pending = 0,
    // Đã claim, đang gọi nhà cung cấp (khóa có hạn: worker chết giữa chừng → dòng được nhặt lại, tra theo mã tham chiếu)
    Issuing = 1,
    Issued = 2,
    Failed = 3,
    Cancelled = 4
}

public class SalesInvoice : Entity
{
    // Một hóa đơn gốc / đơn hàng (unique) — phát hành lại, đối soát đều dựa vào đây
    public int OrderId { get; set; }

    // Mã tham chiếu gửi nhà cung cấp (idempotency phía họ): gọi lại với cùng mã không tạo hóa đơn thứ 2
    [Required, StringLength(50)]
    public string Reference { get; set; } = null!;

    public SalesInvoiceStatus Status { get; set; }

    [StringLength(30)]
    public string? ProviderCode { get; set; }
    [StringLength(50)]
    public string? InvoiceNo { get; set; }
    [StringLength(20)]
    public string? Series { get; set; }
    // Mã tra cứu cho khách trên trang của nhà cung cấp / cơ quan thuế
    [StringLength(100)]
    public string? LookupCode { get; set; }
    public DateTime? IssuedAt { get; set; }
    // OF9 (2026-11-01): thời điểm chuyển quyền sở hữu khi khác lúc phát hành (đơn bán offline: giờ bán tại máy) → ngày hóa đơn gửi
    // nhà cung cấp; null = lúc phát hành (đơn online lập khi giao, đơn tại quầy lập ngay khi bán)
    public DateTime? SoldAt { get; set; }

    // Snapshot lúc tạo (đơn có thể đổi sau đó — hoàn tiền đi qua hóa đơn điều chỉnh, không sửa dòng này)
    [Required, StringLength(3)]
    public string Currency { get; set; } = null!;
    public decimal TotalAmount { get; set; }
    public decimal AmountBeforeTax { get; set; }
    public decimal TaxAmount { get; set; }
    // E4: thuế suất chung khi mọi dòng cùng thuế; null = nhiều thuế suất (xem từng dòng)
    public decimal? VatRatePercent { get; set; }
    // I2: hồ sơ phát hành đã áp (mặc định / cửa hàng), loại hóa đơn, phiên bản bảng luật diện pháp lý
    public int? IssuerProfileId { get; set; }
    public InvoiceKind Kind { get; set; }
    [StringLength(20)]
    public string? RegimeRuleVersion { get; set; }

    // P6b: cá nhân / công ty (công ty: tên đơn vị + MST + địa chỉ bắt buộc — InvoiceBuyerRules)
    public InvoiceBuyerType BuyerType { get; set; }
    [Required, StringLength(200)]
    public string BuyerName { get; set; } = null!;
    [StringLength(200)]
    public string? BuyerEmail { get; set; }
    [StringLength(500)]
    public string? BuyerAddress { get; set; }
    [StringLength(20)]
    public string? BuyerTaxCode { get; set; }

    // Dòng hàng đã chốt (JSON) — gửi y nguyên cho nhà cung cấp ở mọi lần thử
    [Required]
    public string LinesJson { get; set; } = null!;

    public int Attempts { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    public DateTime? LockedUntil { get; set; }
    [StringLength(500)]
    public string? LastError { get; set; }
    // Hết số lần thử tự động → kế toán xử lý (phát hành tay / hủy)
    public DateTime? ReviewRequiredAt { get; set; }
    // Hoàn tiền sau khi đã phát hành → cần hóa đơn điều chỉnh (kế toán làm trên hệ thống nhà cung cấp; qua API: việc sau)
    public DateTime? AdjustmentRequiredAt { get; set; }

    public DateTime? CancelledAt { get; set; }
    public int? CancelledByUserId { get; set; }
    [StringLength(500)]
    public string? CancelReason { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    [ConcurrencyCheck]
    public int Version { get; set; }
}

public class SalesInvoiceConfiguration : IEntityTypeConfiguration<SalesInvoice>
{
    public void Configure(EntityTypeBuilder<SalesInvoice> builder)
    {
        builder.ToTable("SalesInvoices");
        // ⚙️ Idempotency theo đơn: sự kiện "đã giao" tới 2 lần (outbox at-least-once) chỉ tạo 1 hóa đơn
        builder.HasIndex(x => x.OrderId).IsUnique();
        builder.HasIndex(x => x.Reference).IsUnique();
        builder.HasIndex(x => new { x.Status, x.NextAttemptAt });
        builder.HasOne<es.Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        foreach (var money in new[] { nameof(SalesInvoice.TotalAmount), nameof(SalesInvoice.AmountBeforeTax), nameof(SalesInvoice.TaxAmount) })
            builder.Property(money).HasPrecision(18, 2);
        builder.Property(x => x.VatRatePercent).HasPrecision(5, 2);
    }
}
