using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging.Abstractions;
using backend.Tests.Fakes;
using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Khoản thu after-sale qua VNPay (chênh lệch đổi hàng): IPN, mất IPN → QueryDR, kết quả chưa rõ → backoff/review,
// không mở giao dịch mới khi giao dịch cũ chưa có kết quả, không đụng payment/trạng thái của đơn gốc.
// VNPay giả ở mức HTTP (AppHarness.VnPayApi), không gọi sandbox.
public class AfterSalePaymentReconcileTests
{
    private const int CustomerId = 3;
    private const int AdminId = 1;

    internal sealed record Due(AppHarness App, int OrderId, int AfterSaleId, int PaymentId, decimal Amount);

    internal static async Task<Due> PricierExchangeAwaitingPaymentAsync(IDictionary<string, string?>? config = null)
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync(config);
        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(app, orderId, toVariant: 5, reason: ExchangeReason.SpoiledProduct);
        await AfterSaleLogisticsWorkflowTests.ShipReturnToWarehouseAsync(app, afterSaleId);
        await app.RunAsync(sp => sp.GetRequiredService<IAfterSalesService>().ApproveInspection(afterSaleId, "đạt"));

        await using var db = app.CreateDbContext();
        var payment = await db.Payments.AsNoTracking().SingleAsync(x => x.AfterSaleId == afterSaleId);
        return new Due(app, orderId, afterSaleId, payment.Id, payment.Amount);
    }

    internal static async Task<int> OpenLinkAsync(Due due)
    {
        due.App.ActAs(CustomerId, "Customer");
        var url = await due.App.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().CreateAfterSalePaymentUrlAsync(due.AfterSaleId, "127.0.0.1"));
        await due.App.ActAsAdminOperatorAsync(AdminId);
        return int.Parse(Query(url)["vnp_TxnRef"]);
    }

    private static Dictionary<string, string> Query(string url) =>
        new Uri(url).Query.TrimStart('?').Split('&')
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));

    // Lùi tuổi các link để coi như đã hết hạn (VNPay ExpireMinutes 15)
    private static async Task ExpireLinksAsync(Due due)
    {
        await using var db = due.App.CreateDbContext();
        foreach (var txn in db.PaymentTransaction.Where(x => x.PaymentId == due.PaymentId))
            txn.CreatedAt = DateTime.UtcNow.AddMinutes(-30).AddTicks(-(DateTime.UtcNow.Ticks % TimeSpan.TicksPerSecond));
        await db.SaveChangesAsync();
    }

    private static List<KeyValuePair<string, string>> Ipn(int txnRef, decimal amount, string code = "00", string secret = AppHarness.VnPayTestSecret)
    {
        var ipn = new Dictionary<string, string>
        {
            ["vnp_TmnCode"] = "HARNESS1",
            ["vnp_TxnRef"] = txnRef.ToString(),
            ["vnp_Amount"] = ((long)(amount * 100)).ToString(),
            ["vnp_ResponseCode"] = code,
            ["vnp_TransactionStatus"] = code,
            ["vnp_TransactionNo"] = "88001"
        };
        return ipn.Append(new(VnPaySignature.SecureHashKey,
            VnPaySignature.Sign(VnPaySignature.BuildQuery(ipn), secret))).ToList();
    }

    private static async Task<string> SendIpnAsync(AppHarness app, List<KeyValuePair<string, string>> ipn) =>
        (await app.RunAsync(sp => sp.GetRequiredService<IVnPayService>().HandleIpnAsync(ipn))).RspCode;

    private static void ReplyQueryDr(Due due, string code, string status = "") =>
        due.App.VnPayApi.Reply(r => FakeVnPayApiHandler.Json(FakeVnPayApiHandler.QueryDrResult(
            r, AppHarness.VnPayTestSecret, code, status, ((long)(due.Amount * 100)).ToString())));

    private static Task<PaymentReconcileResult> ReconcileAsync(Due due) =>
        due.App.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().ReconcileAfterSalePaymentAsync(due.PaymentId, DateTime.UtcNow));

    private static async Task<(es.Payment Payment, List<PaymentTransaction> Transactions, es.Order Order, es.Payment OrderPayment)> StateAsync(Due due)
    {
        await using var db = due.App.CreateDbContext();
        var payment = await db.Payments.AsNoTracking().SingleAsync(x => x.Id == due.PaymentId);
        var txns = await db.PaymentTransaction.AsNoTracking().Where(x => x.PaymentId == due.PaymentId).OrderBy(x => x.Id).ToListAsync();
        var order = await db.Orders.AsNoTracking().SingleAsync(x => x.Id == due.OrderId);
        var orderPayment = await db.Payments.AsNoTracking().SingleAsync(x => x.OrderId == due.OrderId && x.AfterSaleId == null);
        return (payment, txns, order, orderPayment);
    }

    [Fact]
    public async Task Signed_ipn_pays_the_after_sale_once_and_never_touches_the_order_payment()
    {
        var due = await PricierExchangeAwaitingPaymentAsync();
        await using var _ = due.App;
        var before = await StateAsync(due);
        var txnRef = await OpenLinkAsync(due);

        Assert.Equal("97", await SendIpnAsync(due.App, Ipn(txnRef, due.Amount, secret: "forged")));
        Assert.Equal("04", await SendIpnAsync(due.App, Ipn(txnRef, due.Amount + 1000)));
        Assert.Equal("01", await SendIpnAsync(due.App, Ipn(txnRef + 999, due.Amount)));
        Assert.Equal(PaymentStatus.Pending, (await StateAsync(due)).Payment.PaymentStatus);

        Assert.Equal("00", await SendIpnAsync(due.App, Ipn(txnRef, due.Amount)));
        Assert.Equal("02", await SendIpnAsync(due.App, Ipn(txnRef, due.Amount)));

        var after = await StateAsync(due);
        Assert.Equal(PaymentStatus.Paid, after.Payment.PaymentStatus);
        Assert.Equal((before.Order.PaymentStatus, before.Order.OrderFulfillmentStatus), (after.Order.PaymentStatus, after.Order.OrderFulfillmentStatus));
        Assert.Equal((before.OrderPayment.PaymentStatus, before.OrderPayment.PaidAt), (after.OrderPayment.PaymentStatus, after.OrderPayment.PaidAt));

        await using var db = due.App.CreateDbContext();
        Assert.Empty(await db.PaymentRefunds.AsNoTracking().Where(x => x.PaymentId == due.PaymentId).ToListAsync());

        // Đã trả: không mở link mới
        due.App.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => due.App.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().CreateAfterSalePaymentUrlAsync(due.AfterSaleId, "127.0.0.1")));
    }

    [Fact]
    public async Task Lost_ipn_is_recovered_by_querydr_once_and_a_late_ipn_changes_nothing()
    {
        var due = await PricierExchangeAwaitingPaymentAsync();
        await using var _ = due.App;
        var txnRef = await OpenLinkAsync(due);

        // Link còn mở: không hỏi VNPay, không mở link mới
        Assert.Empty(await due.App.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().GetAfterSalePaymentIdsDueForReconcileAsync(DateTime.UtcNow)));
        due.App.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => due.App.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().CreateAfterSalePaymentUrlAsync(due.AfterSaleId, "127.0.0.1")));
        await due.App.ActAsAdminOperatorAsync(AdminId);

        await ExpireLinksAsync(due);
        Assert.Equal([due.PaymentId], await due.App.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().GetAfterSalePaymentIdsDueForReconcileAsync(DateTime.UtcNow)));

        ReplyQueryDr(due, "00", "00");
        Assert.Equal(PaymentReconcileOutcome.Paid, (await ReconcileAsync(due)).Outcome);
        Assert.Equal(PaymentReconcileOutcome.Paid, (await ReconcileAsync(due)).Outcome);   // lặp: không hỏi lại
        Assert.Single(due.App.VnPayApi.Requests);

        var state = await StateAsync(due);
        Assert.Equal(PaymentStatus.Paid, state.Payment.PaymentStatus);
        Assert.Equal(PaymentStatus.Paid, Assert.Single(state.Transactions).PaymentStatus);

        // IPN tới muộn: đã xác nhận, không nghĩa vụ hoàn tiền; hàng đổi tạo đúng 1 lần
        Assert.Equal("02", await SendIpnAsync(due.App, Ipn(txnRef, due.Amount)));
        await using (var db = due.App.CreateDbContext())
            Assert.Empty(await db.PaymentRefunds.AsNoTracking().Where(x => x.PaymentId == due.PaymentId).ToListAsync());

        var logistics = (IServiceProvider sp) => sp.GetRequiredService<IAfterSaleLogisticsService>();
        var stockBefore = await AfterSaleLogisticsWorkflowTests.StockAsync(due.App, 5, 1);
        await due.App.RunAsync(sp => logistics(sp).CreateReplacementShipmentsAsync(due.AfterSaleId, default));
        var again = await due.App.RunAsync(sp => logistics(sp).CreateReplacementShipmentsAsync(due.AfterSaleId, default));
        Assert.Single(again.Shipments, x => x.Purpose == AfterSaleShipmentPurpose.Replacement);
        Assert.Equal((stockBefore.OnHand, stockBefore.Reserved + 1), await AfterSaleLogisticsWorkflowTests.StockAsync(due.App, 5, 1));
    }

    [Fact]
    public async Task Not_paid_at_vnpay_closes_the_old_transaction_and_allows_a_new_link()
    {
        var due = await PricierExchangeAwaitingPaymentAsync();
        await using var _ = due.App;
        await OpenLinkAsync(due);
        await ExpireLinksAsync(due);
        ReplyQueryDr(due, "91");

        Assert.Equal(PaymentReconcileOutcome.NotPaid, (await ReconcileAsync(due)).Outcome);
        var state = await StateAsync(due);
        Assert.Equal(PaymentStatus.Pending, state.Payment.PaymentStatus);
        Assert.Equal(PaymentStatus.Failed, Assert.Single(state.Transactions).PaymentStatus);
        Assert.Equal(0, state.Payment.ReconcileAttempts);

        var newTxn = await OpenLinkAsync(due);
        Assert.Equal(2, (await StateAsync(due)).Transactions.Count);
        Assert.Equal("00", await SendIpnAsync(due.App, Ipn(newTxn, due.Amount)));
        Assert.Equal(PaymentStatus.Paid, (await StateAsync(due)).Payment.PaymentStatus);
    }

    public static TheoryData<string> Unresolved => new() { "403", "503", "unsigned94", "bad-json" };

    [Theory]
    [MemberData(nameof(Unresolved))]
    public async Task Unclear_vnpay_answers_back_off_flag_review_and_block_a_second_charge(string failure)
    {
        var due = await PricierExchangeAwaitingPaymentAsync(new Dictionary<string, string?>
        {
            ["Orders:UnpaidOnline:IntervalMinutes"] = "5",
            ["Orders:UnpaidOnline:ReconcileReviewAfterAttempts"] = "2"
        });
        await using var _ = due.App;
        await OpenLinkAsync(due);
        await ExpireLinksAsync(due);

        due.App.VnPayApi.Responder = (request, _) => Task.FromResult(failure switch
        {
            "403" => new HttpResponseMessage(System.Net.HttpStatusCode.Forbidden),
            "503" => new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable),
            "unsigned94" => FakeVnPayApiHandler.Json(new Dictionary<string, string> { ["vnp_ResponseCode"] = "94", ["vnp_Message"] = "Request is duplicated" }),
            _ => new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("<html>") }
        });

        Assert.Equal(PaymentReconcileOutcome.Unknown, (await ReconcileAsync(due)).Outcome);

        var state = await StateAsync(due);
        Assert.Equal(PaymentStatus.Pending, state.Payment.PaymentStatus);
        Assert.Equal(PaymentStatus.Pending, Assert.Single(state.Transactions).PaymentStatus);   // không coi là thất bại
        Assert.Equal(1, state.Payment.ReconcileAttempts);
        Assert.NotNull(state.Payment.NextReconcileAt);
        Assert.Null(state.Payment.ReconcileReviewRequiredAt);
        Assert.Empty(await due.App.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().GetAfterSalePaymentIdsDueForReconcileAsync(DateTime.UtcNow)));

        // Không mở giao dịch mới khi giao dịch cũ chưa rõ
        due.App.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => due.App.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().CreateAfterSalePaymentUrlAsync(due.AfterSaleId, "127.0.0.1")));
        await due.App.ActAsAdminOperatorAsync(AdminId);
        Assert.Single((await StateAsync(due)).Transactions);

        // Lần thử thứ 2 (đã qua 2 lần: lần tạo link ở trên cũng hỏi) → cần admin xem; hàng đợi có khoản after-sale
        var review = await StateAsync(due);
        Assert.NotNull(review.Payment.ReconcileReviewRequiredAt);
        var item = Assert.Single(await due.App.RunAsync(sp => sp.GetRequiredService<IOnlinePaymentService>().GetReconciliationQueueAsync(reviewOnly: true)));
        Assert.Equal((due.AfterSaleId, PaymentPurpose.AfterSalePriceGap), (item.AfterSaleId, item.Purpose));

        // Đơn gốc không bị đụng
        Assert.Equal(0, review.OrderPayment.ReconcileAttempts);
        Assert.Equal(PaymentStatus.Paid, review.Order.PaymentStatus);
    }

    [Fact]
    public async Task Ipn_landing_while_querydr_is_running_is_recorded_once_and_reported_paid()
    {
        var due = await PricierExchangeAwaitingPaymentAsync();
        await using var _ = due.App;
        var txnRef = await OpenLinkAsync(due);
        await ExpireLinksAsync(due);

        // VNPay trả lời "chưa thấy" nhưng IPN thành công tới ngay trước khi đóng giao dịch
        due.App.VnPayApi.Responder = async (request, _) =>
        {
            Assert.Equal("00", await SendIpnAsync(due.App, Ipn(txnRef, due.Amount)));
            return FakeVnPayApiHandler.Json(FakeVnPayApiHandler.QueryDrResult(request, AppHarness.VnPayTestSecret, "91"));
        };

        Assert.Equal(PaymentReconcileOutcome.Paid, (await ReconcileAsync(due)).Outcome);

        var state = await StateAsync(due);
        Assert.Equal(PaymentStatus.Paid, state.Payment.PaymentStatus);
        Assert.Equal(PaymentStatus.Paid, Assert.Single(state.Transactions).PaymentStatus);
        Assert.Equal(0, state.Payment.ReconcileAttempts);
        await using var db = due.App.CreateDbContext();
        Assert.Empty(await db.PaymentRefunds.AsNoTracking().Where(x => x.PaymentId == due.PaymentId).ToListAsync());
    }

    [Fact]
    public async Task Manual_reconcile_endpoint_requires_admin()
    {
        var attribute = (Microsoft.AspNetCore.Authorization.AuthorizeAttribute)System.Attribute.GetCustomAttribute(
            typeof(PaymentReconciliationController), typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute))!;
        Assert.Equal("Admin", attribute.Roles);
        await Task.CompletedTask;
    }

    // s15m: một lượt AfterSalePaymentReconcileWorker: link còn mở thì không hỏi VNPay; hết hạn → QueryDR → Paid
    [Fact]
    public async Task Reconcile_worker_recovers_a_lost_ipn_only_after_the_link_expires()
    {
        var due = await PricierExchangeAwaitingPaymentAsync();
        await using var _ = due.App;
        await OpenLinkAsync(due);
        await using var scope = due.App.CreateScope();
        var worker = new AfterSalePaymentReconcileWorker(
            scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(), Options.Create(new UnpaidOrderOptions()),
            new FixedTimeProvider(DateTime.UtcNow), NullLogger<AfterSalePaymentReconcileWorker>.Instance);

        Assert.Equal(0, await worker.RunOnceAsync(default));
        Assert.Empty(due.App.VnPayApi.Requests);

        await ExpireLinksAsync(due);
        ReplyQueryDr(due, "00", "00");
        Assert.Equal(1, await worker.RunOnceAsync(default));
        Assert.Equal(PaymentStatus.Paid, (await StateAsync(due)).Payment.PaymentStatus);
        Assert.Single(due.App.VnPayApi.Requests);
        Assert.Equal(0, await worker.RunOnceAsync(default));
    }
}
