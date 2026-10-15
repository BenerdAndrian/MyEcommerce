using Microsoft.EntityFrameworkCore.ChangeTracking;

// Nghĩa vụ hoàn tiền mới (chờ admin duyệt). Phát trong cùng lần lưu với nghĩa vụ: chưa có Id → theo đơn.
public sealed record RefundObligationCreated(int OrderId, decimal Amount, string Currency, PaymentRefundReason Reason) : DomainEvent;

public sealed record RefundStatusChanged(
    int RefundId,
    int OrderId,
    PaymentRefundStatus From,
    PaymentRefundStatus To,
    decimal Amount,
    string Currency) : DomainEvent;

// Đối soát hoàn tiền / thanh toán mãi không ra kết quả: cần admin kiểm tra (không tự gửi lại)
public sealed record RefundReviewRequired(int RefundId, int OrderId) : DomainEvent;

public sealed record PaymentReviewRequired(int PaymentId, int OrderId) : DomainEvent;

public sealed class RefundChangeEventSource : IEntityChangeEventSource
{
    public IEnumerable<DomainEvent> Collect(IEnumerable<EntityEntry> modifiedEntries)
    {
        foreach (var entry in modifiedEntries)
        {
            if (entry.Entity is PaymentRefund refund)
            {
                if (EntityChanges.Changed<PaymentRefundStatus>(entry, nameof(PaymentRefund.Status), out var from))
                    yield return new RefundStatusChanged(refund.Id, refund.OrderId, from, refund.Status, refund.Amount, refund.Currency);

                if (EntityChanges.BecameSet(entry, nameof(PaymentRefund.ReviewRequiredAt)))
                    yield return new RefundReviewRequired(refund.Id, refund.OrderId);
            }
            else if (entry.Entity is es.Payment payment &&
                     EntityChanges.BecameSet(entry, nameof(es.Payment.ReconcileReviewRequiredAt)))
            {
                yield return new PaymentReviewRequired(payment.Id, payment.OrderId);
            }
        }
    }
}
