using backend.Tests.Fakes;
using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Policy 19: trước khi hủy đơn VNPay quá hạn, QueryDR các giao dịch Pending (IPN có thể trễ).
// VNPay giả ở mức HTTP (AppHarness.VnPayApi), response ký bằng secret test của harness; không gọi sandbox.
public class UnpaidOrderQueryDrWorkflowTests
{
    private const int CustomerId = 3;

    internal sealed record Placed(AppHarness App, int OrderId, int TxnRef, string VnpAmount);

    // Đặt đơn VNPay (1 giao dịch Pending), rồi lùi hạn thanh toán + tuổi link để worker coi là quá hạn
    internal static async Task<Placed> PlaceExpiredVnPayOrderAsync(
        IDictionary<string, string?>? configuration = null,
        bool legacyOrderWithoutDeadline = false,
        int linkAgeMinutes = 40)
    {
        var app = new AppHarness(configuration);
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);

        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        var checkout = await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutMyCartAsync());
        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));
        Assert.NotNull(placed.PaymentUrl);

        await using (var db = app.CreateDbContext())
        {
            var now = DateTime.UtcNow;
            var order = await db.Orders.SingleAsync(x => x.Id == placed.OrderId);
            order.CreatedAt = now.AddMinutes(-120);
            order.PaymentExpiresAt = legacyOrderWithoutDeadline ? null : now.AddMinutes(-1);

            var paymentId = (await db.Payments.SingleAsync(x => x.OrderId == placed.OrderId)).Id;
            foreach (var transaction in db.PaymentTransaction.Where(x => x.PaymentId == paymentId))
                transaction.CreatedAt = now.AddMinutes(-linkAgeMinutes);

            await db.SaveChangesAsync();
        }

        var txnRef = await TxnRefAsync(app, placed.OrderId);
        return new Placed(app, placed.OrderId, txnRef, ((long)(placed.TotalAmount * 100)).ToString());
    }

    private static async Task<int> TxnRefAsync(AppHarness app, int orderId)
    {
        await using var db = app.CreateDbContext();
        var paymentId = (await db.Payments.SingleAsync(x => x.OrderId == orderId)).Id;
        return (await db.PaymentTransaction.SingleAsync(x => x.PaymentId == paymentId)).Id;
    }

    private static Task<bool> ExpireAsync(AppHarness app, int orderId) =>
        app.RunAsync(sp => sp.GetRequiredService<IOrderService>().ExpireUnpaidOrderAsync(orderId));

    private static async Task<(es.Order Order, es.Payment Payment, PaymentTransaction Transaction)> StateAsync(AppHarness app, int orderId)
    {
        await using var db = app.CreateDbContext();
        var order = await db.Orders.AsNoTracking().SingleAsync(x => x.Id == orderId);
        var payment = await db.Payments.AsNoTracking().SingleAsync(x => x.OrderId == orderId);
        var transaction = await db.PaymentTransaction.AsNoTracking().SingleAsync(x => x.PaymentId == payment.Id);
        return (order, payment, transaction);
    }

    private static void ReplyQueryDr(Placed placed, string responseCode, string transactionStatus = "", string? amount = null) =>
        placed.App.VnPayApi.Reply(r => FakeVnPayApiHandler.Json(FakeVnPayApiHandler.QueryDrResult(
            r, AppHarness.VnPayTestSecret, responseCode, transactionStatus, amount ?? placed.VnpAmount)));

    private static async Task AssertUntouchedAsync(Placed placed)
    {
        // Hoãn vì câu trả lời của VNPay, không phải vì dừng sớm trước khi hỏi
        Assert.NotEmpty(placed.App.VnPayApi.Requests);
        var (order, payment, transaction) = await StateAsync(placed.App, placed.OrderId);
        Assert.Equal(OrderFulfillmentStatus.PendingConfirmation, order.OrderFulfillmentStatus);
        Assert.Equal(PaymentStatus.Pending, order.PaymentStatus);
        Assert.Equal(PaymentStatus.Pending, payment.PaymentStatus);
        Assert.Equal(PaymentStatus.Pending, transaction.PaymentStatus);
    }

    private static async Task AssertExpiredAsync(Placed placed)
    {
        var (order, payment, transaction) = await StateAsync(placed.App, placed.OrderId);
        Assert.Equal(OrderFulfillmentStatus.Cancelled, order.OrderFulfillmentStatus);
        Assert.Equal(PaymentStatus.Failed, order.PaymentStatus);
        Assert.Equal(PaymentStatus.Failed, payment.PaymentStatus);
        Assert.Equal(PaymentStatus.Failed, transaction.PaymentStatus);
    }

    [Fact]
    public async Task Paid_at_vnpay_with_missing_ipn_is_recorded_like_an_ipn_and_the_order_is_not_cancelled()
    {
        var placed = await PlaceExpiredVnPayOrderAsync();
        await using var _ = placed.App;
        ReplyQueryDr(placed, "00", "00");

        Assert.False(await ExpireAsync(placed.App, placed.OrderId));

        var body = Assert.Single(placed.App.VnPayApi.Requests).Body;
        Assert.Equal(placed.TxnRef.ToString(), body["vnp_TxnRef"]);
        Assert.Equal("querydr", body["vnp_Command"]);

        var (order, payment, transaction) = await StateAsync(placed.App, placed.OrderId);
        Assert.Equal(OrderFulfillmentStatus.PendingConfirmation, order.OrderFulfillmentStatus);
        Assert.Equal(PaymentStatus.Paid, order.PaymentStatus);
        Assert.Equal(PaymentStatus.Paid, payment.PaymentStatus);
        Assert.NotNull(payment.PaidAt);
        Assert.Equal("14123456", payment.ProviderTransactionId);
        Assert.Equal(PaymentStatus.Paid, transaction.PaymentStatus);

        // IPN tới muộn sau đối soát: đã xác nhận (02), không nghĩa vụ hoàn tiền nào
        var ipn = new Dictionary<string, string>
        {
            ["vnp_TmnCode"] = "HARNESS1",
            ["vnp_TxnRef"] = placed.TxnRef.ToString(),
            ["vnp_Amount"] = placed.VnpAmount,
            ["vnp_ResponseCode"] = "00",
            ["vnp_TransactionStatus"] = "00",
            ["vnp_TransactionNo"] = "14123456"
        };
        var signed = ipn.Append(new(VnPaySignature.SecureHashKey,
            VnPaySignature.Sign(VnPaySignature.BuildQuery(ipn), AppHarness.VnPayTestSecret))).ToList();
        Assert.Equal("02", (await placed.App.RunAsync(sp => sp.GetRequiredService<IVnPayService>().HandleIpnAsync(signed))).RspCode);

        await using var db = placed.App.CreateDbContext();
        Assert.Empty(await db.PaymentRefunds.ToListAsync());

        // Lượt sau: đơn đã thanh toán → không hỏi lại, không hủy
        Assert.False(await ExpireAsync(placed.App, placed.OrderId));
        Assert.Single(placed.App.VnPayApi.Requests);
    }

    [Theory]
    [InlineData("91", "")]   // không tìm thấy giao dịch (khách chưa thanh toán)
    [InlineData("00", "02")] // giao dịch lỗi
    [InlineData("00", "04")] // giao dịch đảo
    [InlineData("00", "01")] // chưa hoàn tất, link đã hết hạn
    public async Task Not_paid_at_vnpay_continues_the_expiry(string responseCode, string transactionStatus)
    {
        var placed = await PlaceExpiredVnPayOrderAsync();
        await using var _ = placed.App;
        ReplyQueryDr(placed, responseCode, transactionStatus);

        Assert.True(await ExpireAsync(placed.App, placed.OrderId));

        await AssertExpiredAsync(placed);
        Assert.Single(placed.App.VnPayApi.Requests);
    }

    [Fact]
    public async Task Unreachable_vnpay_postpones_the_expiry_until_a_later_tick()
    {
        // Harness mặc định trả 503
        var placed = await PlaceExpiredVnPayOrderAsync();
        await using var _ = placed.App;

        Assert.False(await ExpireAsync(placed.App, placed.OrderId));
        await AssertUntouchedAsync(placed);

        // Lượt sau VNPay trả lời "không tìm thấy" → hủy
        ReplyQueryDr(placed, "91");
        Assert.True(await ExpireAsync(placed.App, placed.OrderId));
        await AssertExpiredAsync(placed);
    }

    [Fact]
    public async Task Timeout_postpones_the_expiry()
    {
        var placed = await PlaceExpiredVnPayOrderAsync(new Dictionary<string, string?> { ["VnPay:ApiTimeoutSeconds"] = "1" });
        await using var _ = placed.App;
        placed.App.VnPayApi.Responder = async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK);
        };

        Assert.False(await ExpireAsync(placed.App, placed.OrderId));
        await AssertUntouchedAsync(placed);
    }

    [Theory]
    [InlineData("99", "")]   // lỗi khác
    [InlineData("94", "")]   // gửi trùng
    [InlineData("97", "")]   // VNPay báo sai checksum
    [InlineData("00", "07")] // nghi gian lận
    [InlineData("00", "05")] // đang hoàn tiền
    public async Task Ambiguous_vnpay_answers_postpone_the_expiry(string responseCode, string transactionStatus)
    {
        var placed = await PlaceExpiredVnPayOrderAsync();
        await using var _ = placed.App;
        ReplyQueryDr(placed, responseCode, transactionStatus);

        Assert.False(await ExpireAsync(placed.App, placed.OrderId));
        await AssertUntouchedAsync(placed);
    }

    [Fact]
    public async Task Forged_or_wrong_amount_success_never_marks_paid_or_cancels()
    {
        var placed = await PlaceExpiredVnPayOrderAsync();
        await using var _ = placed.App;

        placed.App.VnPayApi.Reply(r => FakeVnPayApiHandler.Json(
            FakeVnPayApiHandler.QueryDrResult(r, "attacker-secret", "00", "00", placed.VnpAmount)));
        Assert.False(await ExpireAsync(placed.App, placed.OrderId));
        await AssertUntouchedAsync(placed);

        ReplyQueryDr(placed, "00", "00", amount: "100");
        Assert.False(await ExpireAsync(placed.App, placed.OrderId));
        await AssertUntouchedAsync(placed);
    }

    [Fact]
    public async Task Incomplete_transaction_whose_link_is_still_open_postpones_the_expiry()
    {
        // Đơn cũ không có PaymentExpiresAt, grace (1') ngắn hơn hạn link (15'): link 5' tuổi vẫn còn hiệu lực
        var placed = await PlaceExpiredVnPayOrderAsync(
            new Dictionary<string, string?> { ["Orders:UnpaidOnline:ActivePaymentGraceMinutes"] = "1" },
            legacyOrderWithoutDeadline: true,
            linkAgeMinutes: 5);
        await using var _ = placed.App;
        ReplyQueryDr(placed, "00", "01");

        Assert.False(await ExpireAsync(placed.App, placed.OrderId));
        await AssertUntouchedAsync(placed);
    }

    [Fact]
    public async Task Success_for_a_superseded_amount_records_a_refund_obligation_and_the_order_still_expires()
    {
        var placed = await PlaceExpiredVnPayOrderAsync();
        await using var _ = placed.App;
        await using (var db = placed.App.CreateDbContext())
        {
            // Tổng đơn đổi sau khi cấp link (vd. đổi địa chỉ): link cũ mang số tiền cũ
            var payment = await db.Payments.SingleAsync(x => x.OrderId == placed.OrderId);
            payment.Amount += 1000;
            await db.SaveChangesAsync();
        }
        ReplyQueryDr(placed, "00", "00");

        Assert.True(await ExpireAsync(placed.App, placed.OrderId));

        var (order, _, transaction) = await StateAsync(placed.App, placed.OrderId);
        Assert.Equal(OrderFulfillmentStatus.Cancelled, order.OrderFulfillmentStatus);
        Assert.Equal(PaymentStatus.Paid, transaction.PaymentStatus);

        await using var check = placed.App.CreateDbContext();
        var refund = Assert.Single(await check.PaymentRefunds.ToListAsync());
        Assert.Equal(PaymentRefundReason.SupersededAmount, refund.Reason);
        Assert.Equal($"vnpay:superseded:txn:{placed.TxnRef}", refund.IdempotencyKey);
    }

    [Fact]
    public async Task Orders_without_pending_vnpay_transactions_expire_without_calling_vnpay()
    {
        var placed = await PlaceExpiredVnPayOrderAsync();
        await using var _ = placed.App;
        await using (var db = placed.App.CreateDbContext())
        {
            var transaction = await db.PaymentTransaction.SingleAsync(x => x.Id == placed.TxnRef);
            transaction.PaymentStatus = PaymentStatus.Failed; // IPN đã báo lỗi
            await db.SaveChangesAsync();
        }

        Assert.True(await ExpireAsync(placed.App, placed.OrderId));
        Assert.Empty(placed.App.VnPayApi.Requests);
    }

    [Fact]
    public async Task Orders_not_yet_due_are_not_queried()
    {
        var placed = await PlaceExpiredVnPayOrderAsync();
        await using var _ = placed.App;
        await using (var db = placed.App.CreateDbContext())
        {
            var order = await db.Orders.SingleAsync(x => x.Id == placed.OrderId);
            order.PaymentExpiresAt = DateTime.UtcNow.AddMinutes(10);
            await db.SaveChangesAsync();
        }

        Assert.False(await ExpireAsync(placed.App, placed.OrderId));
        Assert.Empty(placed.App.VnPayApi.Requests);
    }

    private static List<KeyValuePair<string, string>> SignedIpn(Placed placed, string responseCode = "00", string transactionStatus = "00")
    {
        var ipn = new Dictionary<string, string>
        {
            ["vnp_TmnCode"] = "HARNESS1",
            ["vnp_TxnRef"] = placed.TxnRef.ToString(),
            ["vnp_Amount"] = placed.VnpAmount,
            ["vnp_ResponseCode"] = responseCode,
            ["vnp_TransactionStatus"] = transactionStatus,
            ["vnp_TransactionNo"] = "14999999"
        };
        return ipn.Append(new(VnPaySignature.SecureHashKey,
            VnPaySignature.Sign(VnPaySignature.BuildQuery(ipn), AppHarness.VnPayTestSecret))).ToList();
    }

    private static Task<VnPayIpnResult> IpnAsync(Placed placed, List<KeyValuePair<string, string>> ipn) =>
        placed.App.RunAsync(sp => sp.GetRequiredService<IVnPayService>().HandleIpnAsync(ipn));

    private static async Task<(Dictionary<int, int> Reserved, int Released)> StockAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        var reserved = await db.Stocks.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.ReservedQuantity);
        var released = await db.InventoryTransactions.AsNoTracking().CountAsync(x => x.Type == InventoryTransactionType.Released);
        return (reserved, released);
    }

    [Fact]
    public async Task Ipn_success_landing_between_querydr_and_the_cancel_wins_and_nothing_is_released()
    {
        var placed = await PlaceExpiredVnPayOrderAsync();
        await using var _ = placed.App;
        var stockBefore = await StockAsync(placed.App);

        // VNPay trả lời "chưa có giao dịch" nhưng IPN thành công tới ngay sau đó, trước transaction hủy đơn
        placed.App.VnPayApi.Responder = async (request, _) =>
        {
            Assert.Equal("00", (await IpnAsync(placed, SignedIpn(placed))).RspCode);
            return FakeVnPayApiHandler.Json(FakeVnPayApiHandler.QueryDrResult(request, AppHarness.VnPayTestSecret, "91"));
        };

        Assert.False(await ExpireAsync(placed.App, placed.OrderId));

        var (order, payment, transaction) = await StateAsync(placed.App, placed.OrderId);
        Assert.Equal(OrderFulfillmentStatus.PendingConfirmation, order.OrderFulfillmentStatus);
        Assert.Equal(PaymentStatus.Paid, order.PaymentStatus);
        Assert.Equal(PaymentStatus.Paid, payment.PaymentStatus);
        Assert.Equal(PaymentStatus.Paid, transaction.PaymentStatus);

        var stockAfter = await StockAsync(placed.App);
        Assert.Equal(stockBefore.Reserved, stockAfter.Reserved);
        Assert.Equal(stockBefore.Released, stockAfter.Released);

        await using var db = placed.App.CreateDbContext();
        Assert.Empty(await db.PaymentRefunds.ToListAsync());

        // Lượt sau: đã thanh toán → không hỏi VNPay nữa
        Assert.False(await ExpireAsync(placed.App, placed.OrderId));
        Assert.Single(placed.App.VnPayApi.Requests);
    }

    [Fact]
    public async Task Expiry_runs_once_stock_is_released_once_and_a_late_ipn_becomes_one_refund_obligation()
    {
        var placed = await PlaceExpiredVnPayOrderAsync();
        await using var _ = placed.App;
        var stockBefore = await StockAsync(placed.App);
        ReplyQueryDr(placed, "91");

        Assert.True(await ExpireAsync(placed.App, placed.OrderId));
        await AssertExpiredAsync(placed);
        var stockAfter = await StockAsync(placed.App);
        Assert.True(stockAfter.Released > stockBefore.Released);
        Assert.True(stockAfter.Reserved.Values.Sum() < stockBefore.Reserved.Values.Sum());

        // Worker chạy lại (lượt sau / 2 instance): không hỏi lại, không trả tồn lần 2
        Assert.False(await ExpireAsync(placed.App, placed.OrderId));
        Assert.Single(placed.App.VnPayApi.Requests);
        var stockAgain = await StockAsync(placed.App);
        Assert.Equal(stockAfter.Reserved, stockAgain.Reserved);
        Assert.Equal(stockAfter.Released, stockAgain.Released);

        // IPN thành công tới sau khi hủy (giao dịch đã Failed): tiền đã thu → 1 nghĩa vụ hoàn; IPN lặp → 02
        Assert.Equal("00", (await IpnAsync(placed, SignedIpn(placed))).RspCode);
        Assert.Equal("02", (await IpnAsync(placed, SignedIpn(placed))).RspCode);

        await using var db = placed.App.CreateDbContext();
        var refund = Assert.Single(await db.PaymentRefunds.ToListAsync());
        Assert.Equal(PaymentRefundReason.PaymentAfterCancellation, refund.Reason);
        var order = await db.Orders.AsNoTracking().SingleAsync(x => x.Id == placed.OrderId);
        Assert.Equal(OrderFulfillmentStatus.Cancelled, order.OrderFulfillmentStatus);
        Assert.Equal(stockAfter.Reserved, (await StockAsync(placed.App)).Reserved);
    }

    [Theory]
    [InlineData(OrderFulfillmentStatus.Cancelled)]
    [InlineData(OrderFulfillmentStatus.Confirmed)]
    [InlineData(OrderFulfillmentStatus.Completed)]
    public async Task Orders_already_cancelled_confirmed_or_completed_are_never_queried_or_cancelled(OrderFulfillmentStatus status)
    {
        var placed = await PlaceExpiredVnPayOrderAsync();
        await using var _ = placed.App;
        await using (var db = placed.App.CreateDbContext())
        {
            var order = await db.Orders.SingleAsync(x => x.Id == placed.OrderId);
            order.OrderFulfillmentStatus = status;
            await db.SaveChangesAsync();
        }
        ReplyQueryDr(placed, "91");

        Assert.False(await ExpireAsync(placed.App, placed.OrderId));
        Assert.Empty(placed.App.VnPayApi.Requests);
        var (after, payment, _) = await StateAsync(placed.App, placed.OrderId);
        Assert.Equal(status, after.OrderFulfillmentStatus);
        Assert.Equal(PaymentStatus.Pending, payment.PaymentStatus);
    }

    [Fact]
    public async Task Signed_answer_for_another_transaction_postpones_the_expiry()
    {
        var placed = await PlaceExpiredVnPayOrderAsync();
        await using var _ = placed.App;
        placed.App.VnPayApi.Reply(r =>
        {
            var other = new Dictionary<string, string>(r) { ["vnp_TxnRef"] = (placed.TxnRef + 1000).ToString() };
            return FakeVnPayApiHandler.Json(FakeVnPayApiHandler.QueryDrResult(other, AppHarness.VnPayTestSecret, "91"));
        });

        Assert.False(await ExpireAsync(placed.App, placed.OrderId));
        await AssertUntouchedAsync(placed);
    }

    [Fact]
    public async Task Unresolved_answers_are_counted_backed_off_flagged_for_review_and_never_cancel()
    {
        var placed = await PlaceExpiredVnPayOrderAsync(new Dictionary<string, string?>
        {
            ["Orders:UnpaidOnline:IntervalMinutes"] = "5",
            ["Orders:UnpaidOnline:ReconcileReviewAfterAttempts"] = "3"
        });
        await using var _ = placed.App;
        ReplyQueryDr(placed, "99");

        Assert.False(await ExpireAsync(placed.App, placed.OrderId));

        await using (var db = placed.App.CreateDbContext())
        {
            var payment = await db.Payments.AsNoTracking().SingleAsync(x => x.OrderId == placed.OrderId);
            Assert.Equal(1, payment.ReconcileAttempts);
            Assert.Equal($"txn {placed.TxnRef}: vnp_ResponseCode 99", payment.LastReconcileResult);
            Assert.NotNull(payment.NextReconcileAt);
            Assert.InRange(payment.NextReconcileAt!.Value - DateTime.UtcNow, TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(5));
            Assert.Null(payment.ReconcileReviewRequiredAt);
        }

        // Worker không lấy lại đơn trước NextReconcileAt (đơn khác không bị chặn)
        Assert.DoesNotContain(placed.OrderId,
            await placed.App.RunAsync(sp => sp.GetRequiredService<IOrderService>().GetExpirableUnpaidOrderIdsAsync()));

        // Admin chạy lại thủ công 2 lần → đủ ngưỡng 3 → cần xem; vẫn không hủy
        Assert.False(await ExpireAsync(placed.App, placed.OrderId));
        Assert.False(await ExpireAsync(placed.App, placed.OrderId));
        await AssertUntouchedAsync(placed);

        var queue = await placed.App.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().GetReconciliationQueueAsync(reviewOnly: true));
        var item = Assert.Single(queue);
        Assert.Equal(placed.OrderId, item.OrderId);
        Assert.Equal(3, item.ReconcileAttempts);
        Assert.NotNull(item.ReconcileReviewRequiredAt);
        Assert.Equal([placed.TxnRef], item.PendingTransactionIds);

        // VNPay trả lời rõ ở lần sau → hủy theo luật; không còn trong hàng chờ
        ReplyQueryDr(placed, "91");
        Assert.True(await ExpireAsync(placed.App, placed.OrderId));
        await AssertExpiredAsync(placed);
        Assert.Empty(await placed.App.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().GetReconciliationQueueAsync(reviewOnly: false)));
    }

    [Fact]
    public async Task Due_orders_are_picked_before_backed_off_ones()
    {
        var placed = await PlaceExpiredVnPayOrderAsync();
        await using var _ = placed.App;
        await using (var db = placed.App.CreateDbContext())
        {
            var payment = await db.Payments.SingleAsync(x => x.OrderId == placed.OrderId);
            payment.ReconcileAttempts = 2;
            payment.NextReconcileAt = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }

        Assert.Contains(placed.OrderId,
            await placed.App.RunAsync(sp => sp.GetRequiredService<IOrderService>().GetExpirableUnpaidOrderIdsAsync()));
    }

    [Fact]
    public void Reconciliation_admin_endpoints_require_the_admin_role()
    {
        var attribute = (Microsoft.AspNetCore.Authorization.AuthorizeAttribute)System.Attribute.GetCustomAttribute(
            typeof(PaymentReconciliationController), typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute))!;
        Assert.Equal("Admin", attribute.Roles);
    }

    // s15l: một lượt của UnpaidOrderExpiryWorker (tách khỏi timer): hủy đơn quá hạn mà VNPay báo không có giao dịch,
    // lượt sau không còn gì để làm
    [Fact]
    public async Task Worker_pass_expires_due_orders_once()
    {
        var placed = await PlaceExpiredVnPayOrderAsync();
        await using var _ = placed.App;
        ReplyQueryDr(placed, "91");

        await using var scope = placed.App.CreateScope();
        var worker = new UnpaidOrderExpiryWorker(
            scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Options.Options.Create(new UnpaidOrderOptions()),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<UnpaidOrderExpiryWorker>.Instance);

        Assert.Equal(1, await worker.RunOnceAsync(default));
        await AssertExpiredAsync(placed);
        Assert.Equal(0, await worker.RunOnceAsync(default));
    }
}
