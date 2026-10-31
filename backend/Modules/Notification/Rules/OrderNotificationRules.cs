using ef;
using Microsoft.EntityFrameworkCore;

// Thông báo theo vòng đời đơn. Mỗi rule: sự kiện → nhóm người nhận → nội dung. Thêm thông báo = thêm rule.
// "Shop" hiện là admin nền tảng; khi có Shop (marketplace M1) đổi sang INotificationRecipients.ShopStaffAsync.
internal static class OrderNotification
{
    public static object Data(int orderId) => new { entityType = "order", entityId = orderId, link = $"/orders/{orderId}" };

    public static string Key(DomainEvent e, string rule, string audience) => $"{e.EventId}:{rule}:{audience}";
}

public sealed class OrderPlacedNotificationRule(INotificationPublisher publisher) : IDomainEventHandler<OrderPlaced>
{
    public Task HandleAsync(OrderPlaced e, CancellationToken cancellationToken) =>
        publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, nameof(OrderPlacedNotificationRule), "customer"),
            NotificationTypes.OrderPlaced,
            "Đặt hàng thành công",
            $"Đơn hàng #{e.OrderId} đã được tạo.",
            [e.UserId],
            OrderNotification.Data(e.OrderId)), cancellationToken);
}

public sealed class OrderPaymentNotificationRule(INotificationPublisher publisher, INotificationRecipients recipients)
    : IDomainEventHandler<OrderPaymentStatusChanged>
{
    // Hoàn tiền: báo theo từng khoản hoàn (RefundStatusNotificationRule), không theo PaymentStatus của đơn
    public async Task HandleAsync(OrderPaymentStatusChanged e, CancellationToken cancellationToken)
    {
        var rule = nameof(OrderPaymentNotificationRule);

        switch (e.To)
        {
            case PaymentStatus.Paid:
                if (e.UserId is int customerId)
                    await publisher.PublishAsync(new NotificationRequest(
                        OrderNotification.Key(e, rule, "customer"), NotificationTypes.OrderPaid,
                        "Thanh toán thành công", $"Đơn hàng #{e.OrderId} đã được thanh toán và đang chờ xác nhận.",
                        [customerId], OrderNotification.Data(e.OrderId)), cancellationToken);
                await publisher.PublishAsync(new NotificationRequest(
                    OrderNotification.Key(e, rule, "shop"), NotificationTypes.OrderNeedsConfirmation,
                    "Đơn hàng mới cần xác nhận", $"Đơn hàng #{e.OrderId} đã thanh toán, cần xác nhận.",
                    await recipients.AdminsAsync(cancellationToken), OrderNotification.Data(e.OrderId)), cancellationToken);
                break;
        }
    }
}

public sealed class OrderStatusNotificationRule(INotificationPublisher publisher, INotificationRecipients recipients, StoreDbContext db)
    : IDomainEventHandler<OrderStatusChanged>
{
    private static readonly Dictionary<OrderFulfillmentStatus, (NotificationTypes Type, string Title, string Message)> CustomerTexts = new()
    {
        [OrderFulfillmentStatus.Confirmed] = (NotificationTypes.OrderConfirmed, "Đơn hàng đã được xác nhận", "Đơn hàng #{0} đã được xác nhận và đang được chuẩn bị."),
        [OrderFulfillmentStatus.InTransit] = (NotificationTypes.OrderShipping, "Đơn hàng đang được vận chuyển", "Đơn hàng #{0} đã được giao cho đơn vị vận chuyển."),
        [OrderFulfillmentStatus.OutForDelivery] = (NotificationTypes.OrderShipping, "Đơn hàng sắp được giao", "Đơn hàng #{0} đang được giao tới bạn."),
        [OrderFulfillmentStatus.Delivered] = (NotificationTypes.OrderDelivered, "Đơn hàng đã giao", "Đơn hàng #{0} đã giao thành công. Hãy kiểm tra và xác nhận đã nhận hàng."),
        [OrderFulfillmentStatus.Completed] = (NotificationTypes.OrderCompleted, "Đơn hàng hoàn tất", "Đơn hàng #{0} đã hoàn tất. Hãy đánh giá sản phẩm bạn đã mua."),
        [OrderFulfillmentStatus.Cancelled] = (NotificationTypes.OrderCancelled, "Đơn hàng đã bị hủy", "Đơn hàng #{0} đã bị hủy."),
        [OrderFulfillmentStatus.DeliveryFailed] = (NotificationTypes.OrderDeliveryFailed, "Giao hàng chưa thành công",
            "Đơn vị vận chuyển chưa giao được đơn hàng #{0}. Shop sẽ liên hệ bạn để giao lại hoặc hoàn tiền.")
    };

    public async Task HandleAsync(OrderStatusChanged e, CancellationToken cancellationToken)
    {
        var rule = nameof(OrderStatusNotificationRule);

        // Khách vãng lai (POS, UserId null): không có tài khoản để báo
        if (e.UserId is int customerId && CustomerTexts.TryGetValue(e.To, out var text))
        {
            await publisher.PublishAsync(new NotificationRequest(
                OrderNotification.Key(e, rule, "customer"), text.Type, text.Title,
                string.Format(System.Globalization.CultureInfo.InvariantCulture, text.Message, e.OrderId),
                [customerId], OrderNotification.Data(e.OrderId)), cancellationToken);
        }

        // Giao thất bại: kho giao + Admin quyết định giao lại (hãng) hay nhận hàng hoàn
        if (e.To == OrderFulfillmentStatus.DeliveryFailed)
        {
            var failedWarehouseIds = await db.Set<OrderWarehouse>()
                .Where(x => x.OrderId == e.OrderId && x.Status == OrderWarehouseStatus.DeliveryFailed)
                .Select(x => x.WarehouseId)
                .Distinct()
                .ToListAsync(cancellationToken);

            await publisher.PublishAsync(new NotificationRequest(
                OrderNotification.Key(e, rule, "staff"), NotificationTypes.OrderDeliveryFailed,
                "Giao hàng thất bại", $"Hãng chưa giao được đơn hàng #{e.OrderId}: liên hệ khách, rồi yêu cầu hãng giao lại hoặc nhận hàng hoàn.",
                (await recipients.WarehouseStaffAsync(failedWarehouseIds, cancellationToken))
                    .Union(await recipients.AdminsAsync(cancellationToken)).ToList(),
                new { entityType = "packing", entityId = e.OrderId, warehouseIds = failedWarehouseIds, link = $"/warehouse/orders/{e.OrderId}" }),
                cancellationToken);
        }

        if (e.To == OrderFulfillmentStatus.Confirmed)
        {
            var warehouseIds = await db.Set<OrderWarehouse>()
                .Where(x => x.OrderId == e.OrderId)
                .Select(x => x.WarehouseId)
                .Distinct()
                .ToListAsync(cancellationToken);

            await publisher.PublishAsync(new NotificationRequest(
                OrderNotification.Key(e, rule, "warehouse"), NotificationTypes.PackingTaskAssigned,
                "Đơn hàng cần đóng gói", $"Đơn hàng #{e.OrderId} đã được xác nhận, cần đóng gói.",
                await recipients.WarehouseStaffAsync(warehouseIds, cancellationToken),
                new { entityType = "packing", entityId = e.OrderId, warehouseIds, link = $"/warehouse/orders/{e.OrderId}" }), cancellationToken);
        }
    }
}
