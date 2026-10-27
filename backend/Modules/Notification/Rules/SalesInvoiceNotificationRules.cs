using ef;
using Microsoft.EntityFrameworkCore;

// P6: khách biết hóa đơn điện tử đã phát hành (số + mã tra cứu); Admin / kế toán biết hóa đơn lỗi cần xử lý tay và hóa đơn
// cần điều chỉnh vì hoàn tiền sau khi phát hành.
public sealed class SalesInvoiceNotificationRule(INotificationPublisher publisher, INotificationRecipients recipients, StoreDbContext db)
    : IDomainEventHandler<SalesInvoiceIssued>,
      IDomainEventHandler<SalesInvoiceReviewRequired>,
      IDomainEventHandler<SalesInvoiceAdjustmentRequired>
{
    private const string Rule = nameof(SalesInvoiceNotificationRule);

    private static object AdminData(int orderId, int invoiceId) =>
        new { entityType = "salesInvoice", entityId = invoiceId, orderId, link = $"/admin/sales-invoices/{invoiceId}" };

    public async Task HandleAsync(SalesInvoiceIssued e, CancellationToken cancellationToken)
    {
        var userId = await db.Set<es.Order>().Where(x => x.Id == e.OrderId).Select(x => x.UserID).FirstOrDefaultAsync(cancellationToken);
        if (userId is not int customerId)
            return;   // khách vãng lai (POS): không có tài khoản để báo
        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, Rule, "customer"), NotificationTypes.SalesInvoiceIssued, "Hóa đơn điện tử đã phát hành",
            $"Hóa đơn số {e.InvoiceNo} cho đơn hàng #{e.OrderId} đã phát hành. Mã tra cứu: {e.LookupCode}.",
            [customerId], OrderNotification.Data(e.OrderId)), cancellationToken);
    }

    public async Task HandleAsync(SalesInvoiceReviewRequired e, CancellationToken cancellationToken) =>
        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, Rule, "shop"), NotificationTypes.SalesInvoiceReviewRequired, "Hóa đơn điện tử cần xử lý",
            $"Chưa phát hành được hóa đơn cho đơn hàng #{e.OrderId}: {e.Reason}",
            await recipients.AdminsAsync(cancellationToken), AdminData(e.OrderId, e.InvoiceId)), cancellationToken);

    public async Task HandleAsync(SalesInvoiceAdjustmentRequired e, CancellationToken cancellationToken) =>
        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, Rule, "shop"), NotificationTypes.SalesInvoiceAdjustmentRequired,
            e.ReminderCount > 0 ? $"Nhắc lần {e.ReminderCount}: hóa đơn điều chỉnh chưa xử lý" : "Hóa đơn điều chỉnh cần làm tay",
            $"Đơn hàng #{e.OrderId}: chưa lập được hóa đơn điều chỉnh / thay thế #{e.AdjustmentId} qua nhà cung cấp ({e.Reason}). " +
            "Lập trên cổng nhà cung cấp rồi ghi số hóa đơn vào hệ thống.",
            await recipients.AdminsAsync(cancellationToken), AdminData(e.OrderId, e.InvoiceId)), cancellationToken);
}
