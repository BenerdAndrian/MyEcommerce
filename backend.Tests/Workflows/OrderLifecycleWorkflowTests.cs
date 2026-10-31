using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Vòng đời đơn VNPay: checkout → đặt hàng → IPN (ký bằng secret test của harness) → admin xác nhận →
// đóng gói → lấy rate → mua label (carrier giả) → tracking → giao. DI thật trên SQLite, không gọi mạng.
public class OrderLifecycleWorkflowTests
{
    private const int CustomerId = 3;
    private const int AdminId = 1;
    private const int WarehouseId = 1;

    private sealed record Placed(AppHarness App, PlaceOrderResultDto Order, Dictionary<string, string> PaymentQuery);

    private static async Task<Placed> PlaceVnPayOrderAsync(Action<IServiceCollection>? services = null)
    {
        var app = services == null ? new AppHarness() : AppHarness.WithServices(null, services);
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);

        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        var checkout = await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutMyCartAsync());
        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));

        var url = new Uri(placed.PaymentUrl!);
        var query = url.Query.TrimStart('?').Split('&')
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));

        Assert.Equal("sandbox.vnpayment.vn", url.Host);
        Assert.Equal(((long)(placed.TotalAmount * 100)).ToString(), query["vnp_Amount"]);
        return new Placed(app, placed, query);
    }

    private static List<KeyValuePair<string, string>> Ipn(Dictionary<string, string> paymentQuery, string code, string? amount = null, string? secret = null)
    {
        var p = new Dictionary<string, string>
        {
            ["vnp_TmnCode"] = paymentQuery["vnp_TmnCode"],
            ["vnp_TxnRef"] = paymentQuery["vnp_TxnRef"],
            ["vnp_Amount"] = amount ?? paymentQuery["vnp_Amount"],
            ["vnp_ResponseCode"] = code,
            ["vnp_TransactionStatus"] = code,
            ["vnp_TransactionNo"] = "90001"
        };
        var hash = VnPaySignature.Sign(VnPaySignature.BuildQuery(p), secret ?? AppHarness.VnPayTestSecret);
        return p.Append(new(VnPaySignature.SecureHashKey, hash)).ToList();
    }

    private static Task<string> SendIpnAsync(AppHarness app, List<KeyValuePair<string, string>> ipn) =>
        app.RunAsync(async sp => (await sp.GetRequiredService<IVnPayService>().HandleIpnAsync(ipn)).RspCode);

    private static async Task<es.Order> OrderAsync(AppHarness app, int orderId)
    {
        await using var db = app.CreateDbContext();
        return await db.Orders.AsNoTracking().SingleAsync(x => x.Id == orderId);
    }

    [Fact]
    public async Task Only_a_valid_signed_ipn_for_the_exact_amount_marks_the_order_paid_once()
    {
        var (app, placed, query) = await PlaceVnPayOrderAsync();
        await using var _ = app;

        // Redirect trình duyệt chỉ đọc trạng thái, không xác nhận thanh toán
        await app.RunAsync(sp => sp.GetRequiredService<IVnPayService>().GetReturnStatusAsync(Ipn(query, "00")));
        Assert.Equal(PaymentStatus.Pending, (await OrderAsync(app, placed.OrderId)).PaymentStatus);

        Assert.Equal("97", await SendIpnAsync(app, Ipn(query, "00", secret: "forged-secret")));
        Assert.Equal("04", await SendIpnAsync(app, Ipn(query, "00", amount: "100")));
        Assert.Equal(PaymentStatus.Pending, (await OrderAsync(app, placed.OrderId)).PaymentStatus);

        Assert.Equal("00", await SendIpnAsync(app, Ipn(query, "00")));
        Assert.Equal("02", await SendIpnAsync(app, Ipn(query, "00")));

        var order = await OrderAsync(app, placed.OrderId);
        Assert.Equal(PaymentStatus.Paid, order.PaymentStatus);
        Assert.Equal(OrderFulfillmentStatus.PendingConfirmation, order.OrderFulfillmentStatus);
    }

    // Đơn đã trả tiền, đóng gói, mua label (carrier giả) → mã vận đơn (dùng chung cho test tracking khác)
    internal static async Task<(AppHarness App, int OrderId, string TrackingCode)> LabelledOrderAsync(Action<IServiceCollection>? services = null)
    {
        var (app, placed, query) = await PlaceVnPayOrderAsync(services);
        Assert.Equal("00", await SendIpnAsync(app, Ipn(query, "00")));
        await app.ActAsAdminOperatorAsync(AdminId);
        await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().ConfirmOrderAsync(placed.OrderId));
        var packing = (IServiceProvider sp) => sp.GetRequiredService<IPackingService>();
        var shipmentId = (await app.RunAsync(sp => packing(sp).GetShipmentsAsync(placed.OrderId, WarehouseId, default))).Single().ShipmentId;
        await app.RunAsync(sp => packing(sp).ConfirmPackingShipmentAsync(shipmentId, default));
        var rates = await app.RunAsync(sp => packing(sp).GetRatesAsync(shipmentId, default));
        await app.RunAsync(sp => packing(sp).BuyLabelAsync(shipmentId, rates.AvailableRates!.Rates.OrderBy(x => x.Rate).First().RateId, default));
        await using var db = app.CreateDbContext();
        return (app, placed.OrderId, (await db.Set<OrderWarehouseShipmentParcelProvider>().SingleAsync()).TrackingNumber!);
    }

    // Live 2026-10-31 (GHN LYLNGU): DeliveredAt + hạn đổi/trả lấy giờ xử lý webhook. Callback có thể tới trễ hàng giờ
    // (app tắt, GHN gửi lại) → mốc phải là giờ hãng báo giao; giờ hãng ở tương lai (đồng hồ lệch) → bây giờ.
    [Theory]
    [InlineData(-180)]
    [InlineData(600)]
    public async Task Delivery_time_and_after_sale_deadline_follow_the_carrier_event_time(int minutesFromNow)
    {
        var (app, orderId, trackingCode) = await LabelledOrderAsync();
        await using var _ = app;
        var deliveredAt = DateTime.UtcNow.AddMinutes(minutesFromNow);
        Task<bool> Track(ShipmentStatus status, DateTime at) => app.RunAsync(sp => sp.GetRequiredService<IShipmentTrackingService>()
            .ApplyCarrierTrackingUpdateAsync(new CarrierTrackingUpdate { TrackingCode = trackingCode, Status = status, OccurredAt = at }, default));

        var before = DateTime.UtcNow;
        Assert.True(await Track(ShipmentStatus.InTransit, deliveredAt.AddMinutes(-60)));
        Assert.True(await Track(ShipmentStatus.Delivered, deliveredAt));
        var after = DateTime.UtcNow;

        var windowDays = await app.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>()
            .GetIntAsync(SalesChannelRules.AfterSalesRequestWindowKey(SalesChannel.Online)));
        await using var db = app.CreateDbContext();
        var order = await db.Orders.AsNoTracking().SingleAsync(x => x.Id == orderId);
        var items = await db.OrderItems.AsNoTracking().Where(x => x.OrderID == orderId).ToListAsync();
        if (minutesFromNow < 0)
        {
            Assert.Equal(deliveredAt, order.DeliveredAt!.Value, TimeSpan.FromMilliseconds(1));
            Assert.All(items, x => Assert.Equal(deliveredAt.AddDays(windowDays), x.AfterSalesDeadline!.Value, TimeSpan.FromMilliseconds(1)));
        }
        else
        {
            Assert.InRange(order.DeliveredAt!.Value, before, after);
            Assert.All(items, x => Assert.InRange(x.AfterSalesDeadline!.Value, before.AddDays(windowDays), after.AddDays(windowDays)));
        }
    }

    [Fact]
    public async Task Paid_order_goes_from_confirmation_to_delivery_with_one_label_and_stock_sold_once()
    {
        var (app, placed, query) = await PlaceVnPayOrderAsync();
        await using var _ = app;
        Assert.Equal("00", await SendIpnAsync(app, Ipn(query, "00")));

        await app.ActAsAdminOperatorAsync(AdminId);
        await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().ConfirmOrderAsync(placed.OrderId));
        Assert.Equal(OrderFulfillmentStatus.Confirmed, (await OrderAsync(app, placed.OrderId)).OrderFulfillmentStatus);

        var packing = (IServiceProvider sp) => sp.GetRequiredService<IPackingService>();
        var shipmentId = (await app.RunAsync(sp => packing(sp).GetShipmentsAsync(placed.OrderId, WarehouseId, default))).Single().ShipmentId;
        await app.RunAsync(sp => packing(sp).ConfirmPackingShipmentAsync(shipmentId, default));
        Assert.Equal(OrderFulfillmentStatus.PackingConfirmed, (await OrderAsync(app, placed.OrderId)).OrderFulfillmentStatus);

        var rates = await app.RunAsync(sp => packing(sp).GetRatesAsync(shipmentId, default));
        var rateId = rates.AvailableRates!.Rates.OrderBy(x => x.Rate).First().RateId;
        await app.RunAsync(sp => packing(sp).BuyLabelAsync(shipmentId, rateId, default));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => packing(sp).BuyLabelAsync(shipmentId, rateId, default)));
        Assert.Single(app.Carrier.BuyRequests);
        Assert.Equal(OrderFulfillmentStatus.LabelPurchased, (await OrderAsync(app, placed.OrderId)).OrderFulfillmentStatus);

        string trackingCode;
        await using (var db = app.CreateDbContext())
            trackingCode = (await db.Set<OrderWarehouseShipmentParcelProvider>().SingleAsync()).TrackingNumber!;

        var tracking = (IServiceProvider sp) => sp.GetRequiredService<IShipmentTrackingService>();
        Task<bool> Track(ShipmentStatus status) => app.RunAsync(sp => tracking(sp).ApplyCarrierTrackingUpdateAsync(
            new CarrierTrackingUpdate { TrackingCode = trackingCode, Status = status, OccurredAt = DateTime.UtcNow }, default));

        // Số đã bán đếm lúc kiện rời kho (xuất bán), một lần
        Dictionary<int, int> quantities, soldBefore;
        await using (var db = app.CreateDbContext())
        {
            quantities = await db.OrderItems.AsNoTracking().Where(x => x.OrderID == placed.OrderId)
                .GroupBy(x => x.ProductVariantID).ToDictionaryAsync(g => g.Key, g => g.Sum(x => x.Quantity));
            soldBefore = await db.Set<ProductVariants>().AsNoTracking().Where(x => quantities.Keys.Contains(x.Id))
                .ToDictionaryAsync(x => x.Id, x => x.SoldQuantity);
        }

        Assert.True(await Track(ShipmentStatus.InTransit));
        Assert.True(await Track(ShipmentStatus.OutForDelivery));
        Assert.True(await Track(ShipmentStatus.Delivered));
        Assert.False(await Track(ShipmentStatus.Delivered)); // trùng → bỏ qua
        Assert.False(await Track(ShipmentStatus.InTransit)); // lùi trạng thái → bỏ qua

        await using (var db = app.CreateDbContext())
        {
            var order = await db.Orders.AsNoTracking().SingleAsync(x => x.Id == placed.OrderId);
            // Policy 7: carrier giao xong chỉ là Delivered, không tự Completed
            Assert.Equal(OrderFulfillmentStatus.Delivered, order.OrderFulfillmentStatus);
            Assert.NotNull(order.DeliveredAt);
            Assert.Null(order.CompletedAt);

            var stock = await db.Stocks.AsNoTracking().Where(x => x.WarehouseID == WarehouseId).ToDictionaryAsync(x => x.ProductVariantID);
            Assert.Equal((50 - 2, 5), (stock[1].OnHand, stock[1].ReservedQuantity)); // seed 50/5
            Assert.Equal((10 - 1, 0), (stock[5].OnHand, stock[5].ReservedQuantity)); // seed 10/0

            var items = await db.OrderItems.AsNoTracking().Where(x => x.OrderID == placed.OrderId).ToListAsync();
            Assert.All(items, x => Assert.Equal(OrderItemReceiptStatus.Delivered, x.ReceiptStatus));
            Assert.All(items, x => Assert.NotNull(x.AfterSalesDeadline));

            Assert.Equal(3, await db.ShipmentTrackingEvent.CountAsync());

            var soldAfter = await db.Set<ProductVariants>().AsNoTracking().Where(x => quantities.Keys.Contains(x.Id))
                .ToDictionaryAsync(x => x.Id, x => x.SoldQuantity);
            Assert.All(quantities, q => Assert.Equal(soldBefore[q.Key] + q.Value, soldAfter[q.Key]));   // webhook lặp không đếm lại
        }

        // Chưa Completed thì chưa được đánh giá
        Assert.False(await app.RunAsync(sp => sp.GetRequiredService<IOrderRepository>().HasUserHasPurchasedProduct(CustomerId, 1)));

        // Chỉ chủ đơn được xác nhận đã nhận hàng
        app.ActAs(2, "Customer");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp =>
            sp.GetRequiredService<IOrderItemLifecycleService>().ConfirmOrderReceivedAsync(placed.OrderId)));

        app.ActAs(CustomerId, "Customer");
        var lifecycle = (IServiceProvider sp) => sp.GetRequiredService<IOrderItemLifecycleService>();
        // Không có after-sale mở: xác nhận cả đơn chốt mọi item → Completed ngay
        Assert.Equal(OrderFulfillmentStatus.Completed, await app.RunAsync(sp => lifecycle(sp).ConfirmOrderReceivedAsync(placed.OrderId)));
        // Gửi lại: idempotent
        Assert.Equal(OrderFulfillmentStatus.Completed, await app.RunAsync(sp => lifecycle(sp).ConfirmOrderReceivedAsync(placed.OrderId)));

        // Webhook trễ/lặp không làm lùi trạng thái cuối
        Assert.False(await Track(ShipmentStatus.Delivered));

        await using (var db = app.CreateDbContext())
        {
            var order = await db.Orders.AsNoTracking().SingleAsync(x => x.Id == placed.OrderId);
            Assert.Equal(OrderFulfillmentStatus.Completed, order.OrderFulfillmentStatus);
            Assert.NotNull(order.CustomerReceivedAt);
            Assert.NotNull(order.CompletedAt);

            var items = await db.OrderItems.AsNoTracking().Where(x => x.OrderID == placed.OrderId).ToListAsync();
            Assert.All(items, x => Assert.Equal(OrderItemReceiptStatus.Confirmed, x.ReceiptStatus));
        }

        Assert.True(await app.RunAsync(sp => sp.GetRequiredService<IOrderRepository>().HasUserHasPurchasedProduct(CustomerId, 1)));
    }
}
