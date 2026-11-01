using System.ComponentModel.DataAnnotations;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

// Refund ledger (policy 6.1). Mỗi dòng = một nghĩa vụ hoàn tiền: tiền khách đã trả mà shop phải hoàn.
// Trạng thái đi theo PaymentRefundStateMachine; mỗi lần chuyển ghi 1 PaymentRefundEvent (append-only,
// idempotency key duy nhất) để audit/đối soát. Dòng đã Completed (thành công) không bao giờ bị sửa:
// điều chỉnh sau đó là một nghĩa vụ mới (bù trừ), không ghi đè lịch sử.
// Chưa gọi API hoàn tiền của provider (VNPay refund cần ủy quyền): admin hoàn ở cổng merchant rồi
// xác nhận Completed kèm mã tham chiếu. SubmittedToProvider/ProviderAccepted dành cho tích hợp provider.
public class PaymentRefund : Entity
{
    public int PaymentId { get; set; }
    public virtual Payment Payment { get; set; } = null!;

    public int OrderId { get; set; }

    // Giao dịch provider cụ thể cần hoàn (null = hoàn theo payment, vd. hủy đơn đã thanh toán)
    public int? PaymentTransactionId { get; set; }
    public virtual PaymentTransaction? PaymentTransaction { get; set; }

    // After-sale + dòng hàng được hoàn (trả hàng); RefundedQuantity = số đơn vị lần hoàn này
    public int? AfterSaleId { get; set; }
    public int? OrderItemId { get; set; }
    // s15t: add-on được hoàn (lý do AfterSaleAddOn); giới hạn tổng hoàn theo từng add-on
    public int? OrderItemAddOnId { get; set; }
    public int? RefundedQuantity { get; set; }

    // Amount = ProductAmount + ShippingAmount + OtherAmount. Tách riêng tiền hàng thực trả, phí ship
    // thực trả đã phân bổ, khoản khác (giao dịch trùng, số tiền cũ, đơn cũ không có snapshot).
    // Voucher không quy đổi thành tiền: được trả lại qua vòng đời promotion usage, không nằm ở đây.
    public decimal Amount { get; set; }
    public decimal ProductAmount { get; set; }
    public decimal ShippingAmount { get; set; }
    public decimal OtherAmount { get; set; }
    public string Currency { get; set; } = null!;

    public PaymentRefundReason Reason { get; set; }

    // Concurrency token: 2 admin/worker cùng chuyển trạng thái thì bên sau nhận 409
    [ConcurrencyCheck]
    public PaymentRefundStatus Status { get; set; }

    // Duy nhất: cùng 1 sự kiện (IPN lặp, retry, kiểm định lặp) không tạo 2 nghĩa vụ
    public string IdempotencyKey { get; set; } = null!;

    // Mã giao dịch hoàn ở provider / cổng merchant
    public string? ProviderReference { get; set; }
    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public int? ApprovedByUserId { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? ProviderAcceptedAt { get; set; }
    public DateTime? FailedAt { get; set; }
    public string? FailureReason { get; set; }
    // Thời điểm xác nhận tiền đã hoàn thành công (provider/cổng merchant)
    public DateTime? CompletedAt { get; set; }
    public int? CompletedByUserId { get; set; }

    // Gửi hoàn tiền qua API provider (B2). ProviderRequestId sinh và LƯU trước khi gọi cổng: duy nhất,
    // là bằng chứng đã có 1 yêu cầu (có thể) đã tới cổng → không bao giờ tự gửi lại; kết quả chưa rõ
    // chỉ được đối soát bằng truy vấn (QueryDR), không gửi lệnh hoàn thứ 2.
    public string? ProviderCode { get; set; }
    public string? ProviderRequestId { get; set; }
    // Giao dịch thanh toán gốc được hoàn ở cổng (khác PaymentTransactionId: cột đó chỉ dành cho giao dịch
    // thừa/trùng và quyết định payment hay transaction đổi trạng thái khi Completed)
    public int? SourceTransactionId { get; set; }
    public int ProviderCheckAttempts { get; set; }
    public DateTime? NextProviderCheckAt { get; set; }
    public string? LastProviderResult { get; set; }
    // Đối soát mãi không ra kết quả: cần admin xem (không tự gửi lại, không tự Failed)
    public DateTime? ReviewRequiredAt { get; set; }

    // s15v HT3 (design/refund-payouts.md): hoàn bằng chuyển khoản tới tài khoản khách (đơn trả tại quầy / không qua cổng).
    // Lưu trên khoản hoàn → chuyển tay hay tự động (TD) đều đọc một chỗ
    public string? RecipientBankName { get; set; }
    public string? RecipientAccountNumber { get; set; }
    public string? RecipientAccountName { get; set; }
    // s15v TD4: chuyển tự động bị chặn (thiếu số dư / vượt hạn mức ngày) — lần báo Admin gần nhất + lý do (báo tối đa một lần / ngày)
    public DateTime? PayoutBlockedAt { get; set; }
    public string? PayoutBlockedReason { get; set; }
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
    // Trả hàng đạt kiểm định: tiền hàng thực trả + phí ship thực trả đã phân bổ của số lượng trả
    AfterSaleReturn,
    // Hàng đổi rẻ hơn giá đã trả của hàng trả: hoàn chênh lệch (policy 22)
    AfterSaleExchangeGap,
    // s15t (user duyệt 2026-10-23): Admin quyết định hoàn phí một add-on của dòng đổi / trả (AddOnRefundRules)
    AfterSaleAddOn,
    // s15v (design/pos-line-cancel.md): hủy riêng một dòng (một phần số lượng) tại quầy trong ca — số tiền theo PosLineCancelRules
    PosLineCancelled,
    // DineIn 2e-2: phần cọc đặt bàn đã trừ vào hóa đơn bàn (bù trừ, hoàn tất không chi tiền)
    ReservationDepositApplied,
    // DineIn 2e-2: trả lại cọc (khách hủy sớm, quán hủy, ngoại lệ của quản lý, phần dư sau bữa ăn)
    ReservationDepositReturned,
    // DineIn 2f: quản lý hủy chia đều → phần khách đã trả được hoàn (chờ quản lý trả thật)
    SplitShareReturned,
    // 2026-11-01 (design/failed-delivery.md DF3): hàng giao thất bại đã hoàn về shop — Admin chốt lỗi của ai
    FailedDelivery,
    // 2026-11-01 (change-of-mind-returns.md AS1): khách đã trả trước phần chênh phí ship trả hàng nhưng yêu cầu đóng mà
    // nhãn trả hàng chưa mua / đã hủy → hoàn lại khoản trả trước
    AfterSalePrepaymentUnused,
    // 2026-11-01 (khoản thu gộp đổi hàng): phí gửi hàng đổi khách đã trả vượt phí nhãn thật → hoàn phần dư lúc hoàn tất
    AfterSaleChargeOverpaid,
}

// Giá trị int giữ nguyên với dữ liệu cũ: 0 = Pending (yêu cầu đã tạo), 1 = Completed (đã hoàn thành công)
public enum PaymentRefundStatus
{
    // Nghĩa vụ đã ghi nhận, chờ admin duyệt
    Pending = 0,
    // Tiền đã hoàn thành công (xác nhận bằng mã tham chiếu của provider/cổng merchant). Trạng thái cuối.
    Completed = 1,
    // Admin duyệt hoàn: CHƯA có tiền đi
    Approved = 2,
    // Đã gửi yêu cầu hoàn sang provider, chưa có kết quả
    SubmittedToProvider = 3,
    // Provider nhận yêu cầu (đang xử lý), chưa xác nhận tiền đã về khách
    ProviderAccepted = 4,
    // Provider từ chối / lỗi: có thể duyệt lại
    Failed = 5,
    // Hủy nghĩa vụ trước khi gửi provider (ghi nhận nhầm): trạng thái cuối
    Cancelled = 6,
}

// Lịch sử sự kiện của ledger (append-only). IdempotencyKey duy nhất: webhook/job/request lặp không ghi trùng.
public class PaymentRefundEvent : Entity
{
    public int PaymentRefundId { get; set; }
    public virtual PaymentRefund PaymentRefund { get; set; } = null!;

    public PaymentRefundStatus? FromStatus { get; set; }
    public PaymentRefundStatus ToStatus { get; set; }

    public decimal Amount { get; set; }
    public string Currency { get; set; } = null!;

    public string IdempotencyKey { get; set; } = null!;
    public string? ProviderReference { get; set; }
    public string? Note { get; set; }

    // Thời điểm sự kiện xảy ra (theo provider nếu có) và lúc hệ thống ghi nhận
    public DateTime OccurredAt { get; set; }
    public DateTime RecordedAt { get; set; }
    public int? ActorUserId { get; set; }
}

public static class PaymentRefundStateMachine
{
    private static readonly Dictionary<PaymentRefundStatus, PaymentRefundStatus[]> Allowed = new()
    {
        [PaymentRefundStatus.Pending] = [PaymentRefundStatus.Approved, PaymentRefundStatus.Cancelled],
        // Hoàn thủ công ở cổng merchant: từ Approved xác nhận Completed bằng mã tham chiếu
        [PaymentRefundStatus.Approved] = [PaymentRefundStatus.SubmittedToProvider, PaymentRefundStatus.Completed, PaymentRefundStatus.Cancelled],
        [PaymentRefundStatus.SubmittedToProvider] = [PaymentRefundStatus.ProviderAccepted, PaymentRefundStatus.Completed, PaymentRefundStatus.Failed],
        [PaymentRefundStatus.ProviderAccepted] = [PaymentRefundStatus.Completed, PaymentRefundStatus.Failed],
        [PaymentRefundStatus.Failed] = [PaymentRefundStatus.Approved, PaymentRefundStatus.Cancelled],
        [PaymentRefundStatus.Completed] = [],
        [PaymentRefundStatus.Cancelled] = [],
    };

    public static bool CanMove(PaymentRefundStatus from, PaymentRefundStatus to) =>
        Allowed.TryGetValue(from, out var targets) && targets.Contains(to);

    // Nghĩa vụ còn hiệu lực (tính vào tổng đã/đang hoàn để không hoàn vượt số đã trả)
    public static bool CountsTowardsRefunded(PaymentRefundStatus status) =>
        status != PaymentRefundStatus.Cancelled;
}

public class PaymentRefundConfiguration :
    IEntityTypeConfiguration<PaymentRefund>,
    IEntityTypeConfiguration<PaymentRefundEvent>
{
    public void Configure(EntityTypeBuilder<PaymentRefund> builder)
    {
        builder.ToTable("PaymentRefunds");

        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.ProductAmount).HasPrecision(18, 2);
        builder.Property(x => x.ShippingAmount).HasPrecision(18, 2);
        builder.Property(x => x.OtherAmount).HasPrecision(18, 2);
        builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(100).IsRequired();
        builder.Property(x => x.ProviderReference).HasMaxLength(100);
        builder.Property(x => x.Note).HasMaxLength(500);
        builder.Property(x => x.FailureReason).HasMaxLength(500);
        builder.Property(x => x.ProviderCode).HasMaxLength(20);
        builder.Property(x => x.ProviderRequestId).HasMaxLength(32);
        builder.Property(x => x.LastProviderResult).HasMaxLength(200);
        builder.Property(x => x.RecipientBankName).HasMaxLength(100);
        builder.Property(x => x.RecipientAccountNumber).HasMaxLength(30);
        builder.Property(x => x.RecipientAccountName).HasMaxLength(100);
        builder.Property(x => x.PayoutBlockedReason).HasMaxLength(300);

        builder.HasIndex(x => x.IdempotencyKey).IsUnique();
        builder.HasIndex(x => x.ProviderRequestId).IsUnique().HasFilter("[ProviderRequestId] IS NOT NULL");
        builder.HasIndex(x => new { x.Status, x.NextProviderCheckAt });

        builder.HasOne<PaymentTransaction>()
            .WithMany()
            .HasForeignKey(x => x.SourceTransactionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.Status, x.CreatedAt });
        builder.HasIndex(x => x.OrderItemId);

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

        builder.HasOne<AfterSales>()
            .WithMany()
            .HasForeignKey(x => x.AfterSaleId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrderItem>()
            .WithMany()
            .HasForeignKey(x => x.OrderItemId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PaymentRefundEvent> builder)
    {
        builder.ToTable("PaymentRefundEvents");

        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(150).IsRequired();
        builder.Property(x => x.ProviderReference).HasMaxLength(100);
        builder.Property(x => x.Note).HasMaxLength(500);

        builder.HasIndex(x => x.IdempotencyKey).IsUnique();
        builder.HasIndex(x => new { x.PaymentRefundId, x.RecordedAt });

        builder.HasOne(x => x.PaymentRefund)
            .WithMany()
            .HasForeignKey(x => x.PaymentRefundId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
