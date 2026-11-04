using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Tiền đã thu mà phải hoàn được ghi thành nghĩa vụ (PaymentRefunds), không chỉ log. Không gọi API hoàn tiền.
public class RefundObligationTests
{
    private const int CustomerId = 3;
    private const int AdminId = 1;

    private static async Task<(AppHarness App, PlaceOrderResultDto Order, Dictionary<string, string> Query)> PlaceAsync()
    {
        var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);
        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        var checkout = await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutMyCartAsync());
        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));
        var query = new Uri(placed.PaymentUrl!).Query.TrimStart('?').Split('&')
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));
        return (app, placed, query);
    }

    private static Task<string> IpnAsync(AppHarness app, Dictionary<string, string> query, string? txnRef = null, string? amount = null)
    {
        var p = new Dictionary<string, string>
        {
            ["vnp_TmnCode"] = query["vnp_TmnCode"],
            ["vnp_TxnRef"] = txnRef ?? query["vnp_TxnRef"],
            ["vnp_Amount"] = amount ?? query["vnp_Amount"],
            ["vnp_ResponseCode"] = "00",
            ["vnp_TransactionStatus"] = "00",
            ["vnp_TransactionNo"] = "90001"
        };
        var signed = p.Append(new(VnPaySignature.SecureHashKey,
            VnPaySignature.Sign(VnPaySignature.BuildQuery(p), AppHarness.VnPayTestSecret))).ToList();
        return app.RunAsync(async sp => (await sp.GetRequiredService<IVnPayService>().HandleIpnAsync(signed)).RspCode);
    }

    // Khách xem khoản hoàn của đơn mình (api/Order/me/{id}/refunds): chỉ đơn của mình, không có khoản đã hủy
    [Fact]
    public async Task Customers_see_the_refunds_of_their_own_orders_only()
    {
        var (app, placed, query) = await PlaceAsync();
        await using var _ = app;
        Assert.Equal("00", await IpnAsync(app, query));
        await app.RunAsync(sp => sp.GetRequiredService<ICancelRequestService>()
            .CancelOrderRequestAsync(placed.OrderId, new CancelOrderRequestDto { Content = "đổi ý" }));

        var refunds = (IServiceProvider sp) => sp.GetRequiredService<IPaymentRefundService>();
        var mine = Assert.Single(await app.RunAsync(sp => refunds(sp).GetForMyOrderAsync(placed.OrderId)));
        Assert.Equal(placed.TotalAmount, mine.Amount);
        Assert.Equal(PaymentRefundStatus.Pending, mine.Status);
        Assert.Equal(PaymentRefundReason.OrderCancelled, mine.Reason);

        // Khách khác không thấy gì của đơn này
        app.ActAs(2, "Customer");
        Assert.Empty(await app.RunAsync(sp => refunds(sp).GetForMyOrderAsync(placed.OrderId)));

        // Khoản bị Admin hủy (ghi nhận nhầm) không hiện với khách
        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => refunds(sp).CancelAsync(mine.RefundId, "ghi nhầm"));
        app.ActAs(CustomerId, "Customer");
        Assert.Empty(await app.RunAsync(sp => refunds(sp).GetForMyOrderAsync(placed.OrderId)));
    }

    [Fact]
    public async Task Cancelling_a_paid_order_records_one_refund_obligation_that_admin_completes()
    {
        var (app, placed, query) = await PlaceAsync();
        await using var _ = app;
        Assert.Equal("00", await IpnAsync(app, query));

        // Khách yêu cầu hủy đơn đã thanh toán, chưa mua label → hủy ngay
        await app.RunAsync(sp => sp.GetRequiredService<ICancelRequestService>()
            .CancelOrderRequestAsync(placed.OrderId, new CancelOrderRequestDto { Content = "đổi ý" }));

        app.ActAs(AdminId, "Admin");
        var refunds = (IServiceProvider sp) => sp.GetRequiredService<IPaymentRefundService>();
        var pending = await app.RunAsync(sp => refunds(sp).GetAsync(PaymentRefundStatus.Pending, 50));
        var refund = Assert.Single(pending);
        Assert.Equal(PaymentRefundReason.OrderCancelled, refund.Reason);
        Assert.Equal(placed.TotalAmount, refund.Amount);
        Assert.Equal("VND", refund.Currency);

        // IPN lặp lại sau khi hủy không tạo nghĩa vụ thứ 2 cho cùng tiền
        Assert.Equal("02", await IpnAsync(app, query));
        Assert.Single(await app.RunAsync(sp => refunds(sp).GetAsync(null, 50)));
        // Lọc theo đơn (live 2026-10-31: Admin không tra được khoản hoàn của một đơn)
        Assert.Single(await app.RunAsync(sp => refunds(sp).GetAsync(null, 50, orderId: placed.OrderId)));
        Assert.Empty(await app.RunAsync(sp => refunds(sp).GetAsync(null, 50, orderId: placed.OrderId + 999)));
        Assert.Empty(await app.RunAsync(sp => refunds(sp).GetAsync(null, 50, afterSaleId: 1)));   // hủy đơn: không thuộc after-sale

        // Tách tiền hàng / phí ship theo snapshot item
        Assert.Equal(refund.Amount, refund.ProductAmount + refund.ShippingAmount + refund.OtherAmount);
        Assert.Equal(0m, refund.OtherAmount);

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp =>
            refunds(sp).CompleteAsync(refund.Id, new CompletePaymentRefundDto { ProviderReference = " " })));

        // Chưa duyệt thì không được xác nhận đã hoàn
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp =>
            refunds(sp).CompleteAsync(refund.Id, new CompletePaymentRefundDto { ProviderReference = "VNP-REFUND-TEST-1" })));

        // Duyệt chưa phải hoàn thành công: payment vẫn Paid
        var approved = await app.RunAsync(sp => refunds(sp).ApproveAsync(refund.Id, "ok"));
        Assert.Equal(PaymentRefundStatus.Approved, approved.Status);
        await using (var db = app.CreateDbContext())
            Assert.Equal(PaymentStatus.Paid, (await db.Payments.AsNoTracking().SingleAsync(x => x.OrderId == placed.OrderId)).PaymentStatus);
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => refunds(sp).ApproveAsync(refund.Id, "again")));

        var done = await app.RunAsync(sp => refunds(sp).CompleteAsync(refund.Id, new CompletePaymentRefundDto { ProviderReference = "VNP-REFUND-TEST-1" }));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp =>
            refunds(sp).CompleteAsync(refund.Id, new CompletePaymentRefundDto { ProviderReference = "again" })));
        // Đã hoàn thành công thì không hủy/sửa được
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => refunds(sp).CancelAsync(refund.Id, "nhầm")));

        Assert.Equal(PaymentRefundStatus.Completed, done.Status);
        Assert.Equal(AdminId, done.CompletedByUserId);

        // Ledger: created → approved → completed, đủ dấu vết
        var events = await app.RunAsync(sp => refunds(sp).GetEventsAsync(refund.Id));
        Assert.Equal(
            [PaymentRefundStatus.Pending, PaymentRefundStatus.Approved, PaymentRefundStatus.Completed],
            events.Select(x => x.ToStatus).ToArray());
        Assert.Equal("VNP-REFUND-TEST-1", events.Last().ProviderReference);

        await using var db2 = app.CreateDbContext();
        Assert.Equal(PaymentStatus.Refunded, (await db2.Payments.AsNoTracking().SingleAsync(x => x.OrderId == placed.OrderId)).PaymentStatus);
        Assert.Equal(PaymentStatus.Refunded, (await db2.Orders.AsNoTracking().SingleAsync(x => x.Id == placed.OrderId)).PaymentStatus);
    }

    [Fact]
    public async Task A_second_successful_vnpay_transaction_for_a_paid_order_becomes_a_refund_obligation_once()
    {
        var (app, placed, query) = await PlaceAsync();
        await using var _ = app;

        // Khách mở link thanh toán lần 2 (vd. tab khác) trước khi trả, rồi trả thành công cả hai
        var url2 = await app.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().CreatePaymentUrlAsync(placed.OrderId, "127.0.0.1"));
        var txn2 = new Uri(url2).Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2))
            .Single(p => p[0] == "vnp_TxnRef")[1];
        Assert.Equal("00", await IpnAsync(app, query));

        Assert.Equal("02", await IpnAsync(app, query, txnRef: txn2));
        Assert.Equal("02", await IpnAsync(app, query, txnRef: txn2));

        app.ActAs(AdminId, "Admin");
        var refund = Assert.Single(await app.RunAsync(sp => sp.GetRequiredService<IPaymentRefundService>().GetAsync(null, 50)));
        Assert.Equal(PaymentRefundReason.DuplicatePayment, refund.Reason);
        Assert.Equal(int.Parse(txn2), refund.PaymentTransactionId);
    }

    [Fact]
    public async Task Customer_can_cancel_an_unpaid_order_after_opening_the_payment_link()
    {
        var (app, placed, _) = await PlaceAsync();
        await using var __ = app;

        // PlaceOrder đã tạo PaymentTransaction (link VNPay) cho payment Pending
        await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().DeleteOrderByIdAsync(placed.OrderId));

        await using var db = app.CreateDbContext();
        Assert.Equal(OrderFulfillmentStatus.Cancelled, (await db.Orders.AsNoTracking().SingleAsync(x => x.Id == placed.OrderId)).OrderFulfillmentStatus);
        Assert.Equal(5, (await db.Stocks.AsNoTracking().SingleAsync(x => x.ProductVariantID == 1 && x.WarehouseID == 1)).ReservedQuantity);
    }
}
