using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Nghĩa vụ hoàn tiền: tiền khách đã trả mà shop phải hoàn. Trước đây chỉ có dòng log "cần hoàn tiền"
// (mất khi log xoay vòng). Chưa gọi API hoàn tiền của provider (cần ủy quyền): admin hoàn ở cổng
// merchant rồi đánh dấu Completed kèm mã tham chiếu.
public class PaymentRefund : Entity
{
    public int PaymentId { get; set; }
    public virtual Payment Payment { get; set; } = null!;

    public int OrderId { get; set; }

    // Giao dịch provider cụ thể cần hoàn (null = hoàn theo payment, vd. hủy đơn đã thanh toán)
    public int? PaymentTransactionId { get; set; }
    public virtual PaymentTransaction? PaymentTransaction { get; set; }

    public decimal Amount { get; set; }
    public string Currency { get; set; } = null!;

    public PaymentRefundReason Reason { get; set; }
    public PaymentRefundStatus Status { get; set; }

    // Duy nhất: cùng 1 sự kiện (IPN lặp, retry) không tạo 2 nghĩa vụ
    public string IdempotencyKey { get; set; } = null!;

    // Mã giao dịch hoàn ở provider / cổng merchant
    public string? ProviderReference { get; set; }
    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public int? CompletedByUserId { get; set; }
}

public enum PaymentRefundReason
{
    // Đơn đã thanh toán bị hủy
    OrderCancelled,
    // IPN thành công tới sau khi đơn đã hủy
    PaymentAfterCancellation,
    // Thêm 1 giao dịch thành công cho payment đã Paid
    DuplicatePayment,
    // Giao dịch trả số tiền cũ (tổng đơn đã đổi)
    SupersededAmount,
}

public enum PaymentRefundStatus
{
    Pending,
    Completed,
}

public class PaymentRefundConfiguration : IEntityTypeConfiguration<PaymentRefund>
{
    public void Configure(EntityTypeBuilder<PaymentRefund> builder)
    {
        builder.ToTable("PaymentRefunds");

        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(100).IsRequired();
        builder.Property(x => x.ProviderReference).HasMaxLength(100);
        builder.Property(x => x.Note).HasMaxLength(500);

        builder.HasIndex(x => x.IdempotencyKey).IsUnique();
        builder.HasIndex(x => new { x.Status, x.CreatedAt });

        builder.HasOne(x => x.Payment)
            .WithMany()
            .HasForeignKey(x => x.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.PaymentTransaction)
            .WithMany()
            .HasForeignKey(x => x.PaymentTransactionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Order>()
            .WithMany()
            .HasForeignKey(x => x.OrderId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
