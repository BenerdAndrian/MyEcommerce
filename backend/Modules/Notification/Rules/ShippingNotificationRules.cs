// Sự cố vận chuyển cần người xử lý (2026-10-31): gửi nhân viên kho của kho giao + Admin. Khách không nhận tự động:
// shop xác minh với hãng rồi báo khách (gửi lại / hoàn tiền) qua luồng thường.
internal static class ShippingNotification
{
    public static object Data(int orderId, int shipmentId, int warehouseId) =>
        new { entityType = "packing", entityId = orderId, shipmentId, warehouseId, link = $"/warehouse/orders/{orderId}" };

    public static async Task<List<int>> StaffAsync(INotificationRecipients recipients, int warehouseId, CancellationToken cancellationToken) =>
        (await recipients.WarehouseStaffAsync([warehouseId], cancellationToken))
            .Union(await recipients.AdminsAsync(cancellationToken))
            .ToList();
}

public sealed class CarrierExceptionNotificationRule(INotificationPublisher publisher, INotificationRecipients recipients)
    : IDomainEventHandler<CarrierExceptionReported>
{
    public async Task HandleAsync(CarrierExceptionReported e, CancellationToken cancellationToken) =>
        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, nameof(CarrierExceptionNotificationRule), "staff"), NotificationTypes.CarrierShipmentException,
            "Hãng vận chuyển báo sự cố",
            $"Vận đơn {e.TrackingCode} của đơn hàng #{e.OrderId}: {e.Description ?? "sự cố"}. Liên hệ hãng để xác minh, rồi gửi lại hoặc hoàn tiền cho khách.",
            await ShippingNotification.StaffAsync(recipients, e.WarehouseId, cancellationToken),
            ShippingNotification.Data(e.OrderId, e.ShipmentId, e.WarehouseId)), cancellationToken);
}

public sealed class ShipmentPickupDelayedNotificationRule(INotificationPublisher publisher, INotificationRecipients recipients)
    : IDomainEventHandler<ShipmentPickupDelayed>
{
    public async Task HandleAsync(ShipmentPickupDelayed e, CancellationToken cancellationToken) =>
        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, nameof(ShipmentPickupDelayedNotificationRule), "staff"), NotificationTypes.ShipmentPickupDelayed,
            "Hãng chưa lấy hàng",
            $"Đơn hàng #{e.OrderId}{(e.TrackingCode == null ? "" : $" (vận đơn {e.TrackingCode})")} đã mua nhãn hơn {e.Hours} giờ mà hãng chưa lấy hàng: kiểm tra kiện và liên hệ hãng.",
            await ShippingNotification.StaffAsync(recipients, e.WarehouseId, cancellationToken),
            ShippingNotification.Data(e.OrderId, e.ShipmentId, e.WarehouseId)), cancellationToken);
}

public sealed class FailedDeliveryUnhandledNotificationRule(INotificationPublisher publisher, INotificationRecipients recipients)
    : IDomainEventHandler<FailedDeliveryUnhandled>
{
    public async Task HandleAsync(FailedDeliveryUnhandled e, CancellationToken cancellationToken) =>
        await publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, nameof(FailedDeliveryUnhandledNotificationRule), "staff"), NotificationTypes.FailedDeliveryUnhandled,
            "Giao thất bại chưa xử lý",
            $"Đơn hàng #{e.OrderId} giao thất bại hơn {e.Hours} giờ mà chưa ai xử lý: liên hệ khách, rồi yêu cầu hãng giao lại hoặc cho hoàn.",
            await ShippingNotification.StaffAsync(recipients, e.WarehouseId, cancellationToken),
            ShippingNotification.Data(e.OrderId, e.ShipmentId, e.WarehouseId)), cancellationToken);
}
