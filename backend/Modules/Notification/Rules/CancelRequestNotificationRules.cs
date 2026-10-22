using ef;
using Microsoft.EntityFrameworkCore;

// Yêu cầu hủy đơn đã có label: admin cần hủy label rồi duyệt/từ chối. Hủy xong → OrderStatusChanged (Cancelled).
internal static class CancelRequestNotification
{
    public static object Data(int cancelRequestId, int orderId, string link) =>
        new { entityType = "cancelRequest", entityId = cancelRequestId, orderId, link };
}

public sealed class CancelRequestSubmittedNotificationRule(INotificationPublisher publisher, INotificationRecipients recipients)
    : IDomainEventHandler<CancelRequestSubmitted>
{
    public async Task HandleAsync(CancelRequestSubmitted e, CancellationToken cancellationToken)
    {
        var rule = nameof(CancelRequestSubmittedNotificationRule);

        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, rule, "customer"), NotificationTypes.CancelRequestCreated,
            "Đã gửi yêu cầu hủy đơn", $"Yêu cầu hủy đơn hàng #{e.OrderId} đã được gửi, shop sẽ xử lý sớm.",
            [e.UserId], CancelRequestNotification.Data(e.CancelRequestId, e.OrderId, $"/orders/{e.OrderId}")), cancellationToken);

        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, rule, "shop"), NotificationTypes.CancelRequestCreated,
            "Yêu cầu hủy đơn cần xử lý",
            $"Khách yêu cầu hủy đơn hàng #{e.OrderId} (đã mua nhãn vận chuyển): hủy nhãn rồi duyệt hoặc từ chối.",
            await recipients.AdminsAsync(cancellationToken),
            CancelRequestNotification.Data(e.CancelRequestId, e.OrderId, $"/admin/cancel-requests/{e.CancelRequestId}")), cancellationToken);
    }
}

public sealed class CancelRequestStateNotificationRule(
    INotificationPublisher publisher,
    INotificationRecipients recipients,
    StoreDbContext db) : IDomainEventHandler<CancelRequestStateChanged>
{
    public async Task HandleAsync(CancelRequestStateChanged e, CancellationToken cancellationToken)
    {
        var rule = nameof(CancelRequestStateNotificationRule);

        switch (e.To)
        {
            case CancellationRequestStates.Rejected:
                // s15k: kèm lý do Admin nhập
                var rejectReason = await db.Set<es.CancellationRequest>()
                    .Where(x => x.Id == e.CancelRequestId)
                    .Select(x => x.RejectReason)
                    .FirstOrDefaultAsync(cancellationToken);
                await publisher.PublishAsync(new NotificationRequest(
                    OrderNotification.Key(e, rule, "customer"), NotificationTypes.CancelRequestRejected,
                    "Yêu cầu hủy đơn bị từ chối",
                    (string.IsNullOrWhiteSpace(rejectReason) ? "" : $"Lý do: {rejectReason} ") +
                    $"Đơn hàng #{e.OrderId} sẽ tiếp tục được xử lý và giao tới bạn.",
                    [e.UserId], CancelRequestNotification.Data(e.CancelRequestId, e.OrderId, $"/orders/{e.OrderId}")), cancellationToken);

                // Label đã hủy trong lúc xử lý yêu cầu: kho phải mua lại trước khi giao
                var warehouseIds = await db.Set<OrderWarehouse>()
                    .Where(x => x.OrderId == e.OrderId &&
                                x.Shipments.Any(s => s.LabelPurchaseStatus == LabelPurchaseStatus.NeedsReplacement))
                    .Select(x => x.WarehouseId)
                    .Distinct()
                    .ToListAsync(cancellationToken);

                if (warehouseIds.Count > 0)
                {
                    await publisher.PublishAsync(new NotificationRequest(
                        OrderNotification.Key(e, rule, "warehouse"), NotificationTypes.ShippingLabelNeedsReplacement,
                        "Cần mua lại nhãn vận chuyển",
                        $"Yêu cầu hủy đơn hàng #{e.OrderId} bị từ chối sau khi nhãn đã hủy: mua lại nhãn để giao hàng.",
                        await recipients.WarehouseStaffAsync(warehouseIds, cancellationToken),
                        new { entityType = "packing", entityId = e.OrderId, warehouseIds, link = $"/warehouse/orders/{e.OrderId}" }),
                        cancellationToken);
                }
                break;

            case CancellationRequestStates.NeedsResolution:
                await publisher.PublishAsync(new NotificationRequest(
                    OrderNotification.Key(e, rule, "shop"), NotificationTypes.CancelRequestNeedsResolution,
                    "Chưa hủy được nhãn vận chuyển",
                    $"Chưa hủy được nhãn của đơn hàng #{e.OrderId}: thử hủy lại hoặc từ chối yêu cầu hủy.",
                    await recipients.AdminsAsync(cancellationToken),
                    CancelRequestNotification.Data(e.CancelRequestId, e.OrderId, $"/admin/cancel-requests/{e.CancelRequestId}")), cancellationToken);
                break;
        }
    }
}
