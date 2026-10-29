using es;

// s15v CC1c (design/store-fulfilment.md §9): khách nhận đơn online tại quầy = "giao thành công" theo đúng luồng giao thường
// (ShipmentTrackingService khi carrier báo giao): kiện → Delivered, hàng đang giữ thành đã bán, ghi sự kiện giao, tính lại
// trạng thái kiện → kho → đơn, bắt đầu hạn đổi / trả (MarkDeliveredItems; hóa đơn / điểm nghe OrderStatusChanged như đơn giao).
// Chưa trả tiền → ghi khoản thanh toán của đơn là đã trả bằng phương thức quầy (tiền mặt / chuyển khoản).
// Lõi không biết cửa hàng / ca: module POS gọi trong transaction của nó (caller SaveChanges).
public sealed record CounterSettlement(int PaymentMethodId, string? Reference);

public interface IStorePickupHandover
{
    Task HandOverAsync(int orderId, int shipmentId, CounterSettlement? settlement, DateTime at, CancellationToken ct = default);
}

public sealed class StorePickupHandover(
    IOrderRepository orders,
    IPaymentRepository payments,
    IInventoryService inventory,
    IFulfillmentService fulfillment,
    IOrderItemLifecycleService lifecycle,
    IShipmentTrackingEventsRepository trackingEvents) : IStorePickupHandover
{
    public async Task HandOverAsync(int orderId, int shipmentId, CounterSettlement? settlement, DateTime at, CancellationToken ct = default)
    {
        var order = await orders.GetWithFulfillmentAsync(orderId) ?? throw new NotFoundException("Không tìm thấy đơn hàng.");
        if (order.FulfilmentMethod != FulfilmentMethod.StorePickup)
            throw new BadRequestException("Đơn này không phải đơn nhận tại cửa hàng.");
        if (order.OrderFulfillmentStatus == OrderFulfillmentStatus.Cancelled)
            throw new ConflictException("Đơn đã bị hủy, không giao được.");

        var shipment = order.OrderWarehouses.SelectMany(x => x.Shipments).SingleOrDefault(x => x.Id == shipmentId)
                       ?? throw new NotFoundException("Không tìm thấy kiện của đơn.");
        if (shipment.CheckoutShippingMethod != ShippingMethodType.StorePickup ||
            shipment.Parcels.Count == 0 || shipment.Parcels.Any(x => x.Status != ParcelStatus.PackingConfirmed))
            throw new ConflictException("Kiện chưa đóng gói xong hoặc đã được giao.");

        var payment = await payments.GetPaymentByOrderId(orderId) ?? throw new NotFoundException("Không tìm thấy khoản thanh toán của đơn.");
        if (payment.PaymentStatus != PaymentStatus.Paid)
        {
            // Không thu tiền thì không giao (cùng transaction thu + giao)
            if (settlement == null)
                throw new BadRequestException($"Khách chưa trả tiền: thu {payment.Amount:N0} tại quầy trước khi giao.");
            payment.PaymentMethodId = settlement.PaymentMethodId;
            payment.PaymentStatus = PaymentStatus.Paid;
            payment.PaidAt = at;
            payment.ProviderTransactionId = settlement.Reference;
            order.PaymentStatus = PaymentStatus.Paid;
        }

        // Hàng đang giữ của kiện (kể cả quà / vật tư add-on) thành đã bán — như lúc carrier lấy hàng
        foreach (var parcel in shipment.Parcels)
        {
            foreach (var item in parcel.ParcelItems)
                await inventory.SaleStockAsync(new SaleInventoryDto
                {
                    ProductVariantID = item.ProductVariantId,
                    WarehouseID = shipment.OrderWarehouse.WarehouseId,
                    SaleProductQuantity = item.Quantity,
                    OrderId = orderId
                });
            parcel.Status = ParcelStatus.Delivered;
        }

        await trackingEvents.AddAsync(new ShipmentTrackingEvent
        {
            OrderWarehouseShipmentId = shipment.Id,
            status = ShipmentStatus.Delivered,
            Description = "Khách nhận hàng tại cửa hàng",
            OccuredAt = at
        });
        shipment.UpdatedAt = at;

        await fulfillment.RecalculateStatuses(order);
        await lifecycle.MarkDeliveredItemsAsync(order);
        order.UpdatedAt = at;
    }
}
