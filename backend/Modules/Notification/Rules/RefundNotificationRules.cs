using ef;
using Microsoft.EntityFrameworkCore;

// Refund ledger: admin biết nghĩa vụ cần duyệt / lỗi / cần kiểm tra; khách biết tiền đang hoàn và đã hoàn (kèm số tiền).
// Thay cho thông báo "Hoàn tiền" theo PaymentStatus của đơn: hoàn một phần lần 2 không đổi PaymentStatus nên trước đây không báo.
internal static class RefundNotification
{
    public static object AdminData(int orderId, int? refundId = null) =>
        new { entityType = "paymentRefund", entityId = refundId, orderId, link = $"/admin/payment-refunds?orderId={orderId}" };

    public static object CustomerData(int orderId) => OrderNotification.Data(orderId);

    public static string ReasonText(PaymentRefundReason reason) => reason switch
    {
        PaymentRefundReason.OrderCancelled => "đơn đã thanh toán bị hủy",
        PaymentRefundReason.PaymentAfterCancellation => "thanh toán tới sau khi đơn đã hủy",
        PaymentRefundReason.DuplicatePayment => "thanh toán trùng",
        PaymentRefundReason.SupersededAmount => "giao dịch số tiền cũ",
        PaymentRefundReason.AfterSaleReturn => "trả hàng",
        PaymentRefundReason.AfterSaleExchangeGap => "chênh lệch đổi hàng",
        _ => reason.ToString()
    };
}

public sealed class RefundObligationNotificationRule(INotificationPublisher publisher, INotificationRecipients recipients)
    : IDomainEventHandler<RefundObligationCreated>
{
    public async Task HandleAsync(RefundObligationCreated e, CancellationToken cancellationToken) =>
        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, nameof(RefundObligationNotificationRule), "shop"), NotificationTypes.RefundPending,
            "Khoản hoàn tiền cần duyệt",
            $"Hoàn {AfterSaleNotification.Money(e.Amount, e.Currency)} cho đơn hàng #{e.OrderId} ({RefundNotification.ReasonText(e.Reason)}).",
            await recipients.AdminsAsync(cancellationToken),
            RefundNotification.AdminData(e.OrderId)), cancellationToken);
}

public sealed class RefundStatusNotificationRule(INotificationPublisher publisher, INotificationRecipients recipients, StoreDbContext db)
    : IDomainEventHandler<RefundStatusChanged>,
      IDomainEventHandler<RefundReviewRequired>,
      IDomainEventHandler<PaymentReviewRequired>,
      IDomainEventHandler<RefundPayoutBlocked>
{
    private const string Rule = nameof(RefundStatusNotificationRule);

    public async Task HandleAsync(RefundStatusChanged e, CancellationToken cancellationToken)
    {
        var amount = AfterSaleNotification.Money(e.Amount, e.Currency);

        switch (e.To)
        {
            case PaymentRefundStatus.ProviderAccepted:
                await ToCustomer(e, e.OrderId, NotificationTypes.RefundProcessing, "Đang hoàn tiền",
                    $"Yêu cầu hoàn {amount} cho đơn hàng #{e.OrderId} đã được gửi tới cổng thanh toán; tiền về tài khoản theo thời gian xử lý của ngân hàng.",
                    cancellationToken);
                break;

            case PaymentRefundStatus.Completed:
                await ToCustomer(e, e.OrderId, NotificationTypes.RefundCompleted, "Hoàn tiền thành công",
                    $"Đã hoàn {amount} cho đơn hàng #{e.OrderId}.", cancellationToken);
                break;

            case PaymentRefundStatus.Failed:
                await ToAdmins(e, NotificationTypes.RefundFailed, "Hoàn tiền thất bại",
                    $"Khoản hoàn #{e.RefundId} ({amount}) của đơn hàng #{e.OrderId} thất bại: kiểm tra và duyệt lại.",
                    RefundNotification.AdminData(e.OrderId, e.RefundId), cancellationToken);
                break;
        }
    }

    public Task HandleAsync(RefundReviewRequired e, CancellationToken cancellationToken) =>
        ToAdmins(e, NotificationTypes.RefundReviewRequired, "Khoản hoàn tiền cần kiểm tra",
            $"Chưa đối soát được kết quả khoản hoàn #{e.RefundId} của đơn hàng #{e.OrderId} với cổng thanh toán.",
            RefundNotification.AdminData(e.OrderId, e.RefundId), cancellationToken);

    // s15v TD4: Admin nạp tiền tài khoản chi / nâng hạn mức, hoặc tự chuyển rồi xác nhận
    public Task HandleAsync(RefundPayoutBlocked e, CancellationToken cancellationToken) =>
        ToAdmins(e, NotificationTypes.RefundPayoutBlocked, "Chưa chuyển được tiền hoàn",
            $"Khoản hoàn #{e.RefundId} của đơn hàng #{e.OrderId} ({AfterSaleNotification.Money(e.Amount, e.Currency)}): {e.Reason}. Nạp thêm tiền / tăng hạn mức, hoặc tự chuyển rồi xác nhận.",
            RefundNotification.AdminData(e.OrderId, e.RefundId), cancellationToken);

    public Task HandleAsync(PaymentReviewRequired e, CancellationToken cancellationToken) =>
        ToAdmins(e, NotificationTypes.PaymentReviewRequired, "Thanh toán cần kiểm tra",
            $"Chưa đối soát được thanh toán #{e.PaymentId} của đơn hàng #{e.OrderId} với cổng thanh toán.",
            new { entityType = "payment", entityId = e.PaymentId, orderId = e.OrderId, link = $"/admin/orders/{e.OrderId}" },
            cancellationToken);

    private async Task ToCustomer(DomainEvent e, int orderId, NotificationTypes type, string title, string message, CancellationToken cancellationToken)
    {
        var userId = await db.Set<es.Order>().Where(x => x.Id == orderId).Select(x => x.UserID).FirstOrDefaultAsync(cancellationToken);
        if (userId is not int customerId)
            return;   // khách vãng lai (POS): không có tài khoản để báo

        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, Rule, "customer"), type, title, message,
            [customerId], RefundNotification.CustomerData(orderId)), cancellationToken);
    }

    private async Task ToAdmins(DomainEvent e, NotificationTypes type, string title, string message, object data, CancellationToken cancellationToken) =>
        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, Rule, "shop"), type, title, message,
            await recipients.AdminsAsync(cancellationToken), data), cancellationToken);
}
