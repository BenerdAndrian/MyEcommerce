using backend.Tests.Infrastructure;
using backend.Tests.Workflows;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Shipping;

// Giao thất bại (design/failed-delivery.md DF1–DF6, user duyệt 2026-11-01; phát hiện khi live GHN LYLN6T):
// yêu cầu hãng giao lại / cho hoàn, kho nhận hàng hoàn (tốt nhập lại kho, hỏng ghi nhận), Admin chốt lỗi → nghĩa vụ hoàn, nhắc việc.
public class FailedDeliveryTests
{
    private const int AdminId = 1;
    private const int CustomerId = 3;

    private sealed class FakeCarrierActions : ICarrierFailedDeliveryActions
    {
        public List<(string Action, IReadOnlyList<string> Codes)> Calls { get; } = [];
        public string ProviderCode => "EasyPost";   // mã của carrier giả trong harness

        public Task<IReadOnlyList<CarrierActionResult>> RequestRedeliveryAsync(IReadOnlyList<string> trackingCodes, string? providerShopId, CancellationToken cancellationToken) =>
            Answer("redeliver", trackingCodes);

        public Task<IReadOnlyList<CarrierActionResult>> RequestReturnAsync(IReadOnlyList<string> trackingCodes, string? providerShopId, CancellationToken cancellationToken) =>
            Answer("return", trackingCodes);

        private Task<IReadOnlyList<CarrierActionResult>> Answer(string action, IReadOnlyList<string> codes)
        {
            Calls.Add((action, codes));
            return Task.FromResult<IReadOnlyList<CarrierActionResult>>(codes.Select(x => new CarrierActionResult(x, true, "OK")).ToList());
        }
    }

    private static IFailedDeliveryService Service(IServiceProvider sp) => sp.GetRequiredService<IFailedDeliveryService>();

    private static Task<bool> TrackAsync(AppHarness app, string code, ShipmentStatus status, DateTime? at = null) =>
        app.RunAsync(sp => sp.GetRequiredService<IShipmentTrackingService>().ApplyCarrierTrackingUpdateAsync(
            new CarrierTrackingUpdate { TrackingCode = code, Status = status, Description = $"GHN: {status}", OccurredAt = at ?? DateTime.UtcNow }, default));

    private static async Task<(AppHarness App, int OrderId, int ShipmentId, FakeCarrierActions Carrier)> FailedOrderAsync(bool withCarrierActions = true, DateTime? failedAt = null)
    {
        var carrier = new FakeCarrierActions();
        var (app, orderId, code) = await OrderLifecycleWorkflowTests.LabelledOrderAsync(withCarrierActions
            ? s => s.AddSingleton<ICarrierFailedDeliveryActions>(carrier)
            : null);
        Assert.True(await TrackAsync(app, code, ShipmentStatus.InTransit, failedAt?.AddHours(-1)));
        Assert.True(await TrackAsync(app, code, ShipmentStatus.DeliveryFailed, failedAt));
        await using var db = app.CreateDbContext();
        var shipmentId = (await db.Set<OrderWarehouseShipment>().AsNoTracking().SingleAsync(x => x.OrderWarehouse.OrderId == orderId)).Id;
        return (app, orderId, shipmentId, carrier);
    }

    private static async Task<Dictionary<int, int>> OnHandAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        return await db.Stocks.AsNoTracking().Where(x => x.WarehouseID == 1).ToDictionaryAsync(x => x.ProductVariantID, x => x.OnHand);
    }

    [Fact]
    public async Task Customer_fault_redelivery_request_receipt_and_refund_keep_shipping_and_deduct_the_return_fee()
    {
        var (app, orderId, shipmentId, carrier) = await FailedOrderAsync();
        await using var _ = app;

        // DF1: lý do bắt buộc; gọi hãng với đúng mã vận đơn; nhật ký có kết quả từng mã
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Service(sp).RequestCarrierActionAsync(orderId, shipmentId,
            new FailedDeliveryCarrierActionDto { Action = FailedDeliveryActionType.Redeliver }, default)));
        var afterCall = await app.RunAsync(sp => Service(sp).RequestCarrierActionAsync(orderId, shipmentId,
            new FailedDeliveryCarrierActionDto { Action = FailedDeliveryActionType.ReturnToSender, Reason = "Khách từ chối nhận" }, default));
        var call = Assert.Single(carrier.Calls);
        Assert.Equal("return", call.Action);
        Assert.Equal(afterCall.Shipments.Single().Parcels.Select(x => x.TrackingCode), call.Codes);
        Assert.All(afterCall.LastCarrierResults, x => Assert.True(x.Accepted));
        Assert.Single(afterCall.Actions, x => x.Action == FailedDeliveryActionType.ReturnToSender && x.Reason == "Khách từ chối nhận" && x.UserId == AdminId);
        var adminName = await TestFixtures.UserNameAsync(app, AdminId);   // nhật ký hiện tên người thao tác
        Assert.Contains(afterCall.Actions, x => x.UserId == AdminId && x.UserName == adminName);

        // Chốt khi còn kiện giao thất bại → 400; khách không thao tác được
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Service(sp).ResolveAsync(orderId,
            new FailedDeliveryResolveDto { Fault = FailedDeliveryFault.Customer }, default)));
        app.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAnyAsync<Exception>(() => app.RunAsync(sp => Service(sp).ReceiveReturnedAsync(orderId, shipmentId, new FailedDeliveryReceiptDto(), default)));
        await app.ActAsAdminOperatorAsync(AdminId);

        // DF2: phiếu nhận lại phải khớp số đã gửi; dòng đầu 1 hỏng, còn lại tốt → chỉ hàng tốt nhập lại kho
        var lines = afterCall.Shipments.Single().Parcels.SelectMany(x => x.Items)
            .GroupBy(x => x.OrderItemId).Select(x => new FailedDeliveryReceiptLine { OrderItemId = x.Key, Good = x.Sum(i => i.Good) }).ToList();
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Service(sp).ReceiveReturnedAsync(orderId, shipmentId,
            new FailedDeliveryReceiptDto { Lines = [new() { OrderItemId = lines[0].OrderItemId, Good = 1 }] }, default)));
        (lines[0].Good, lines[0].Damaged) = (lines[0].Good - 1, 1);
        var before = await OnHandAsync(app);
        Dictionary<int, int> variantOf;
        await using (var db = app.CreateDbContext())
            variantOf = await db.OrderItems.AsNoTracking().Where(x => x.OrderID == orderId).ToDictionaryAsync(x => x.Id, x => x.ProductVariantID);

        var received = await app.RunAsync(sp => Service(sp).ReceiveReturnedAsync(orderId, shipmentId,
            new FailedDeliveryReceiptDto { Lines = lines, Note = "Hộp móp 1 cái" }, default));
        Assert.Equal(OrderFulfillmentStatus.Returned, received.OrderStatus);
        Assert.All(received.Shipments.Single().Parcels, x => Assert.Equal(ParcelStatus.Returned, x.Status));
        var after = await OnHandAsync(app);
        foreach (var line in lines)
            Assert.Equal(before[variantOf[line.OrderItemId]] + line.Good, after[variantOf[line.OrderItemId]]);
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Service(sp).ReceiveReturnedAsync(orderId, shipmentId,
            new FailedDeliveryReceiptDto { Lines = lines }, default)));

        // DF3: lỗi khách → hoàn tiền hàng − phí hoàn, giữ phí ship; chốt một lần
        await using (var db = app.CreateDbContext())
        {
            db.Set<BusinessSetting>().Add(new() { Key = BusinessSettingKeys.ShippingRefusedDeliveryReturnFee, Value = "10000", UpdatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        decimal product;
        await using (var db = app.CreateDbContext())
            product = (await db.OrderItems.AsNoTracking().Where(x => x.OrderID == orderId).ToListAsync())
                .Sum(x => OrderItemPricing.PaidProductAmount(x) + OrderItemPricing.PaidAddOnsAmount(x));
        var resolved = await app.RunAsync(sp => Service(sp).ResolveAsync(orderId, new FailedDeliveryResolveDto { Fault = FailedDeliveryFault.Customer, Note = "Khách từ chối" }, default));
        Assert.True(resolved.Resolved);
        var refund = Assert.Single(await app.RunAsync(sp => sp.GetRequiredService<IPaymentRefundService>().GetAsync(null, 50, orderId: orderId)));
        Assert.Equal((PaymentRefundReason.FailedDelivery, product - 10_000m, 0m), (refund.Reason, refund.ProductAmount, refund.ShippingAmount));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Service(sp).ResolveAsync(orderId,
            new FailedDeliveryResolveDto { Fault = FailedDeliveryFault.ShopOrCarrier }, default)));
    }

    [Fact]
    public async Task Shop_fault_refunds_product_and_shipping_and_an_unsupported_carrier_fails_closed()
    {
        var (app, orderId, shipmentId, _) = await FailedOrderAsync(withCarrierActions: false);
        await using var __ = app;

        var error = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Service(sp).RequestCarrierActionAsync(orderId, shipmentId,
            new FailedDeliveryCarrierActionDto { Action = FailedDeliveryActionType.Redeliver, Reason = "Giao lại" }, default)));
        Assert.Contains("cổng của hãng", error.Message);

        var detail = await app.RunAsync(sp => Service(sp).GetAsync(orderId, default));
        // 2026-11-05: phiếu nhận lại kèm tên hàng + SKU (kho đếm theo tên)
        Assert.All(detail.Shipments.Single().Parcels.SelectMany(x => x.Items),
            x => Assert.False(string.IsNullOrEmpty(x.ProductName) || string.IsNullOrEmpty(x.Sku)));
        var lines = detail.Shipments.Single().Parcels.SelectMany(x => x.Items).GroupBy(x => x.OrderItemId)
            .Select(x => new FailedDeliveryReceiptLine { OrderItemId = x.Key, Good = x.Sum(i => i.Good) }).ToList();
        await app.RunAsync(sp => Service(sp).ReceiveReturnedAsync(orderId, shipmentId, new FailedDeliveryReceiptDto { Lines = lines }, default));
        await app.RunAsync(sp => Service(sp).ResolveAsync(orderId, new FailedDeliveryResolveDto { Fault = FailedDeliveryFault.ShopOrCarrier }, default));

        await using var db = app.CreateDbContext();
        var items = await db.OrderItems.AsNoTracking().Where(x => x.OrderID == orderId).ToListAsync();
        var refund = Assert.Single(await app.RunAsync(sp => sp.GetRequiredService<IPaymentRefundService>().GetAsync(null, 50, orderId: orderId)));
        Assert.Equal(items.Sum(x => OrderItemPricing.PaidProductAmount(x) + OrderItemPricing.PaidAddOnsAmount(x)), refund.ProductAmount);
        Assert.Equal(items.Sum(OrderItemPricing.PaidShippingAmount), refund.ShippingAmount);
        Assert.All(items, x => Assert.Equal(x.Quantity, x.ReturnedQuantity));
    }

    [Fact]
    public async Task Unhandled_failed_delivery_reminds_once_and_not_after_someone_acted()
    {
        var (app, orderId, shipmentId, _) = await FailedOrderAsync(failedAt: DateTime.UtcNow.AddHours(-30));
        await using var __ = app;
        Task<int> CheckAsync() => app.RunAsync(sp => sp.GetRequiredService<IFailedDeliveryReminderService>().CheckAsync());

        Assert.Equal(1, await CheckAsync());
        Assert.Equal(0, await CheckAsync());
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        await using (var db = app.CreateDbContext())
            Assert.True(await db.UserNotifications.AnyAsync(x => x.UserId == AdminId && x.Notification.NotificationType == NotificationTypes.FailedDeliveryUnhandled));

        // Đơn khác: đã có người yêu cầu giao lại → không nhắc
        var (app2, order2, shipment2, _) = await FailedOrderAsync(failedAt: DateTime.UtcNow.AddHours(-30));
        await using var ___ = app2;
        await app2.RunAsync(sp => Service(sp).RequestCarrierActionAsync(order2, shipment2,
            new FailedDeliveryCarrierActionDto { Action = FailedDeliveryActionType.Redeliver, Reason = "Hẹn lại giờ giao" }, default));
        Assert.Equal(0, await app2.RunAsync(sp => sp.GetRequiredService<IFailedDeliveryReminderService>().CheckAsync()));
    }
}
