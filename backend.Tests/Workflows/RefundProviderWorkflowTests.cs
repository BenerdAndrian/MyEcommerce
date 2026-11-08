using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging.Abstractions;
using System.Net;
using backend.Tests.Fakes;
using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// B2: hoàn tiền qua API VNPay (handler giả, không gọi mạng). Đơn được thanh toán bằng IPN đã ký, hủy → nghĩa vụ,
// admin duyệt → gửi ĐÚNG 1 lệnh hoàn; kết quả chưa rõ chỉ được đối soát bằng QueryDR, không bao giờ gửi lại.
public class RefundProviderWorkflowTests
{
    private const int CustomerId = 3;
    private const int AdminId = 1;
    private const string PaidTransactionNo = "90001";

    private sealed record Paid(AppHarness App, PlaceOrderResultDto Order, int TxnRef, int RefundId);

    private static IPaymentRefundService Refunds(IServiceProvider sp) => sp.GetRequiredService<IPaymentRefundService>();

    // Đặt đơn → IPN thành công → khách hủy → nghĩa vụ hoàn (Pending); approve = duyệt luôn
    private static async Task<Paid> PaidAndCancelledAsync(bool approve = true)
    {
        var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);
        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        var checkout = await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutMyCartAsync());
        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));
        var query = ParseQuery(placed.PaymentUrl!);

        Assert.Equal("00", await IpnAsync(app, query));

        await app.RunAsync(sp => sp.GetRequiredService<ICancelRequestService>()
            .CancelOrderRequestAsync(placed.OrderId, new CancelOrderRequestDto { Content = "đổi ý" }));

        app.ActAs(AdminId, "Admin");
        var refund = Assert.Single(await app.RunAsync(sp => Refunds(sp).GetAsync(PaymentRefundStatus.Pending, 50)));

        if (approve)
            await app.RunAsync(sp => Refunds(sp).ApproveAsync(refund.Id, "ok"));

        return new Paid(app, placed, int.Parse(query["vnp_TxnRef"]), refund.Id);
    }

    private static Dictionary<string, string> ParseQuery(string url) =>
        new Uri(url).Query.TrimStart('?').Split('&')
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));

    private static Task<string> IpnAsync(AppHarness app, Dictionary<string, string> query)
    {
        var p = new Dictionary<string, string>
        {
            ["vnp_TmnCode"] = query["vnp_TmnCode"],
            ["vnp_TxnRef"] = query["vnp_TxnRef"],
            ["vnp_Amount"] = query["vnp_Amount"],
            ["vnp_ResponseCode"] = "00",
            ["vnp_TransactionStatus"] = "00",
            ["vnp_TransactionNo"] = PaidTransactionNo
        };
        var signed = p.Append(new(VnPaySignature.SecureHashKey,
            VnPaySignature.Sign(VnPaySignature.BuildQuery(p), AppHarness.VnPayTestSecret))).ToList();
        return app.RunAsync(async sp => (await sp.GetRequiredService<IVnPayService>().HandleIpnAsync(signed)).RspCode);
    }

    private static List<Dictionary<string, string>> Sent(AppHarness app, string command)
    {
        lock (app.VnPayApi.Requests)
            return app.VnPayApi.Requests.Where(x => x.Body["vnp_Command"] == command).Select(x => x.Body).ToList();
    }

    // refund → responder theo lệnh; querydr → queryResponder (mặc định 503)
    private static void Reply(
        AppHarness app,
        Func<Dictionary<string, string>, HttpResponseMessage> refund,
        Func<Dictionary<string, string>, HttpResponseMessage>? querydr = null) =>
        app.VnPayApi.Reply(r => r["vnp_Command"] == "refund"
            ? refund(r)
            : querydr?.Invoke(r) ?? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

    private static HttpResponseMessage RefundReply(Dictionary<string, string> r, string code, string status = "", string? amount = null, bool sign = true) =>
        FakeVnPayApiHandler.Json(FakeVnPayApiHandler.RefundResult(r, AppHarness.VnPayTestSecret, code, status, amount, sign: sign));

    private static HttpResponseMessage QueryDrReply(Dictionary<string, string> r, string type, string status, string amount) =>
        FakeVnPayApiHandler.Json(FakeVnPayApiHandler.QueryDrResult(r, AppHarness.VnPayTestSecret, "00", status, amount, "77005", type));

    private static async Task<(es.Payment Payment, es.Order Order)> PaymentAsync(Paid paid)
    {
        await using var db = paid.App.CreateDbContext();
        return (
            await db.Payments.AsNoTracking().SingleAsync(x => x.OrderId == paid.Order.OrderId),
            await db.Orders.AsNoTracking().SingleAsync(x => x.Id == paid.Order.OrderId));
    }

    [Fact]
    public async Task Approved_full_refund_is_sent_once_and_a_signed_success_completes_it()
    {
        var paid = await PaidAndCancelledAsync();
        await using var _ = paid.App;
        Reply(paid.App, r => RefundReply(r, "00", "00"));

        var done = await paid.App.RunAsync(sp => Refunds(sp).SubmitToProviderAsync(paid.RefundId));

        Assert.Equal(PaymentRefundStatus.Completed, done.Status);
        Assert.Equal("77001", done.ProviderReference);
        Assert.Equal("VNPAY", done.ProviderCode);
        Assert.Equal(paid.TxnRef, done.SourceTransactionId);
        Assert.Null(done.NextProviderCheckAt);

        var sent = Assert.Single(Sent(paid.App, "refund"));
        Assert.Equal("02", sent["vnp_TransactionType"]);
        Assert.Equal(paid.TxnRef.ToString(), sent["vnp_TxnRef"]);
        Assert.Equal(((long)(paid.Order.TotalAmount * 100)).ToString(), sent["vnp_Amount"]);
        Assert.Equal(PaidTransactionNo, sent["vnp_TransactionNo"]);
        Assert.Equal(done.ProviderRequestId, sent["vnp_RequestId"]);
        Assert.Equal($"admin-{AdminId}", sent["vnp_CreateBy"]);
        Assert.Equal(
            VnPaySignature.Sign(VnPayQueryClient.RefundRequestHashData(sent), AppHarness.VnPayTestSecret),
            sent["vnp_SecureHash"]);

        var (payment, order) = await PaymentAsync(paid);
        Assert.Equal(PaymentStatus.Refunded, payment.PaymentStatus);
        Assert.Equal(PaymentStatus.Refunded, order.PaymentStatus);

        // Ledger: created → approved → submitted → completed
        var events = await paid.App.RunAsync(sp => Refunds(sp).GetEventsAsync(paid.RefundId));
        Assert.Equal(
            [PaymentRefundStatus.Pending, PaymentRefundStatus.Approved, PaymentRefundStatus.SubmittedToProvider, PaymentRefundStatus.Completed],
            events.Select(x => x.ToStatus).ToArray());

        // Gửi lại / đối soát sau khi đã Completed: không có lệnh hoàn thứ 2, không gọi cổng
        await Assert.ThrowsAsync<ConflictException>(() => paid.App.RunAsync(sp => Refunds(sp).SubmitToProviderAsync(paid.RefundId)));
        var again = await paid.App.RunAsync(sp => Refunds(sp).ReconcileWithProviderAsync(paid.RefundId));
        Assert.Equal(PaymentRefundStatus.Completed, again.Status);
        Assert.Single(paid.App.VnPayApi.Requests);
    }

    [Fact]
    public async Task Obligation_or_approval_alone_never_calls_the_provider_or_changes_the_payment()
    {
        var paid = await PaidAndCancelledAsync(approve: false);
        await using var _ = paid.App;
        Reply(paid.App, r => RefundReply(r, "00", "00"));

        await Assert.ThrowsAsync<BadRequestException>(() => paid.App.RunAsync(sp => Refunds(sp).SubmitToProviderAsync(paid.RefundId)));
        await paid.App.RunAsync(sp => Refunds(sp).ApproveAsync(paid.RefundId, "ok"));

        Assert.Empty(paid.App.VnPayApi.Requests);
        Assert.Equal(PaymentStatus.Paid, (await PaymentAsync(paid)).Payment.PaymentStatus);
    }

    [Theory]
    [InlineData("95")]
    [InlineData("91")]
    [InlineData("97")]
    [InlineData("03")]
    public async Task Signed_rejection_fails_the_refund_and_a_new_approval_sends_a_new_request(string code)
    {
        var paid = await PaidAndCancelledAsync();
        await using var _ = paid.App;
        Reply(paid.App, r => RefundReply(r, code));

        var failed = await paid.App.RunAsync(sp => Refunds(sp).SubmitToProviderAsync(paid.RefundId));

        Assert.Equal(PaymentRefundStatus.Failed, failed.Status);
        Assert.Contains(code, failed.FailureReason);
        Assert.Equal(PaymentStatus.Paid, (await PaymentAsync(paid)).Payment.PaymentStatus);

        // Từ chối rõ ràng → không có tiền đi → được duyệt lại và gửi lệnh mới (mã yêu cầu mới)
        Reply(paid.App, r => RefundReply(r, "00", "00"));
        await paid.App.RunAsync(sp => Refunds(sp).ApproveAsync(paid.RefundId, "thử lại"));
        var done = await paid.App.RunAsync(sp => Refunds(sp).SubmitToProviderAsync(paid.RefundId));

        Assert.Equal(PaymentRefundStatus.Completed, done.Status);
        var sent = Sent(paid.App, "refund");
        Assert.Equal(2, sent.Count);
        Assert.NotEqual(sent[0]["vnp_RequestId"], sent[1]["vnp_RequestId"]);
    }

    public static TheoryData<string, Func<Dictionary<string, string>, HttpResponseMessage>> Unclear => new()
    {
        { "http 503", _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) },
        { "unsigned success", r => RefundReply(r, "00", "00", sign: false) },
        { "94 already requested", r => RefundReply(r, "94") },
        { "99 other", r => RefundReply(r, "99") },
        { "success, wrong amount", r => RefundReply(r, "00", "00", amount: "100") },
        { "success, unknown status", r => RefundReply(r, "00", "01") },
        { "not json", _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>") } },
    };

    [Theory]
    [MemberData(nameof(Unclear))]
    public async Task Unclear_answer_keeps_the_refund_submitted_and_it_is_never_resent(
        string _,
        Func<Dictionary<string, string>, HttpResponseMessage> answer)
    {
        var paid = await PaidAndCancelledAsync();
        await using var __ = paid.App;
        Reply(paid.App, answer);

        var submitted = await paid.App.RunAsync(sp => Refunds(sp).SubmitToProviderAsync(paid.RefundId));

        Assert.Equal(PaymentRefundStatus.SubmittedToProvider, submitted.Status);
        Assert.NotNull(submitted.ProviderRequestId);
        Assert.NotNull(submitted.NextProviderCheckAt);
        Assert.Equal(PaymentStatus.Paid, (await PaymentAsync(paid)).Payment.PaymentStatus);

        // Không gửi lại, không đánh thất bại tay (sẽ mở đường gửi lệnh thứ 2)
        await Assert.ThrowsAsync<ConflictException>(() => paid.App.RunAsync(sp => Refunds(sp).SubmitToProviderAsync(paid.RefundId)));
        await Assert.ThrowsAsync<ConflictException>(() => paid.App.RunAsync(sp =>
            Refunds(sp).FailAsync(paid.RefundId, new FailPaymentRefundDto { Reason = "timeout" })));
        await Assert.ThrowsAsync<ConflictException>(() => paid.App.RunAsync(sp => Refunds(sp).CancelAsync(paid.RefundId, "nhầm")));

        // Đối soát chỉ dùng QueryDR: VNPay báo đã hoàn toàn phần đúng số tiền → Completed
        Reply(paid.App,
            r => RefundReply(r, "00", "00"),
            r => QueryDrReply(r, "02", "00", ((long)(paid.Order.TotalAmount * 100)).ToString()));
        var done = await paid.App.RunAsync(sp => Refunds(sp).ReconcileWithProviderAsync(paid.RefundId));

        Assert.Equal(PaymentRefundStatus.Completed, done.Status);
        Assert.Equal("77005", done.ProviderReference);
        Assert.Single(Sent(paid.App, "refund"));
        Assert.Single(Sent(paid.App, "querydr"));
        Assert.Equal(PaymentStatus.Refunded, (await PaymentAsync(paid)).Payment.PaymentStatus);
    }

    [Fact]
    public async Task Late_results_move_accepted_to_completed_through_querydr_only()
    {
        var paid = await PaidAndCancelledAsync();
        await using var _ = paid.App;
        var amount = ((long)(paid.Order.TotalAmount * 100)).ToString();
        Reply(paid.App, r => RefundReply(r, "00", "05"));

        var accepted = await paid.App.RunAsync(sp => Refunds(sp).SubmitToProviderAsync(paid.RefundId));
        Assert.Equal(PaymentRefundStatus.ProviderAccepted, accepted.Status);
        Assert.Equal(PaymentStatus.Paid, (await PaymentAsync(paid)).Payment.PaymentStatus);

        // Ngân hàng đang xử lý (06) → vẫn Accepted, tăng số lần kiểm
        Reply(paid.App, r => RefundReply(r, "00", "00"), r => QueryDrReply(r, "02", "06", amount));
        var still = await paid.App.RunAsync(sp => Refunds(sp).ReconcileWithProviderAsync(paid.RefundId));
        Assert.Equal(PaymentRefundStatus.ProviderAccepted, still.Status);
        Assert.Equal(1, still.ProviderCheckAttempts);

        // QueryDR chưa thấy giao dịch hoàn (type 01) → không kết luận, không gửi lại
        Reply(paid.App, r => RefundReply(r, "00", "00"), r => QueryDrReply(r, "01", "00", amount));
        Assert.Equal(PaymentRefundStatus.ProviderAccepted,
            (await paid.App.RunAsync(sp => Refunds(sp).ReconcileWithProviderAsync(paid.RefundId))).Status);

        Reply(paid.App, r => RefundReply(r, "00", "00"), r => QueryDrReply(r, "02", "00", amount));
        var done = await paid.App.RunAsync(sp => Refunds(sp).ReconcileWithProviderAsync(paid.RefundId));

        Assert.Equal(PaymentRefundStatus.Completed, done.Status);
        Assert.Single(Sent(paid.App, "refund"));
        Assert.Equal(PaymentStatus.Refunded, (await PaymentAsync(paid)).Payment.PaymentStatus);
    }

    [Fact]
    public async Task Querydr_reporting_a_rejected_refund_fails_it()
    {
        var paid = await PaidAndCancelledAsync();
        await using var _ = paid.App;
        Reply(paid.App, _ => new HttpResponseMessage(HttpStatusCode.GatewayTimeout));
        await paid.App.RunAsync(sp => Refunds(sp).SubmitToProviderAsync(paid.RefundId));

        Reply(paid.App, _ => new HttpResponseMessage(HttpStatusCode.GatewayTimeout),
            r => QueryDrReply(r, "02", "09", ((long)(paid.Order.TotalAmount * 100)).ToString()));
        var failed = await paid.App.RunAsync(sp => Refunds(sp).ReconcileWithProviderAsync(paid.RefundId));

        Assert.Equal(PaymentRefundStatus.Failed, failed.Status);
        Assert.Equal(PaymentStatus.Paid, (await PaymentAsync(paid)).Payment.PaymentStatus);
        Assert.Single(Sent(paid.App, "refund"));
    }

    [Fact]
    public async Task Unresolved_refunds_back_off_and_are_flagged_for_review()
    {
        var paid = await PaidAndCancelledAsync();
        await using var _ = paid.App;
        Reply(paid.App, _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var submitted = await paid.App.RunAsync(sp => Refunds(sp).SubmitToProviderAsync(paid.RefundId));

        // Chưa đến hạn thì worker không chọn
        Assert.Empty(await paid.App.RunAsync(sp => Refunds(sp).GetDueForProviderCheckAsync(DateTime.UtcNow)));
        Assert.Equal([paid.RefundId],
            await paid.App.RunAsync(sp => Refunds(sp).GetDueForProviderCheckAsync(submitted.NextProviderCheckAt!.Value)));

        PaymentRefundDto last = submitted;
        for (var i = 0; i < 6; i++)
            last = await paid.App.RunAsync(sp => Refunds(sp).ReconcileWithProviderAsync(paid.RefundId));

        Assert.Equal(PaymentRefundStatus.SubmittedToProvider, last.Status);
        Assert.Equal(6, last.ProviderCheckAttempts);
        Assert.NotNull(last.ReviewRequiredAt);
        Assert.Contains("HTTP 503", last.LastProviderResult);
        Assert.Single(Sent(paid.App, "refund"));
        Assert.Equal(6, Sent(paid.App, "querydr").Count);

        // Backoff có trần (Orders:UnpaidOnline: 5 phút x 2^(n-1), tối đa 60)
        Assert.InRange(last.NextProviderCheckAt!.Value - DateTime.UtcNow, TimeSpan.FromMinutes(59), TimeSpan.FromMinutes(61));

        // Admin vẫn có thể chốt tay bằng mã tham chiếu đã kiểm ở cổng merchant
        var manual = await paid.App.RunAsync(sp =>
            Refunds(sp).CompleteAsync(paid.RefundId, new CompletePaymentRefundDto { ProviderReference = "MERCHANT-PORTAL-1" }));
        Assert.Equal(PaymentRefundStatus.Completed, manual.Status);
        Assert.Empty(await paid.App.RunAsync(sp => Refunds(sp).GetDueForProviderCheckAsync(DateTime.UtcNow.AddDays(1))));
    }

    [Fact]
    public async Task Two_admins_submitting_at_once_send_exactly_one_request()
    {
        var paid = await PaidAndCancelledAsync();
        await using var _ = paid.App;
        var gate = new TaskCompletionSource();
        paid.App.VnPayApi.Responder = async (r, ct) =>
        {
            await gate.Task.WaitAsync(ct);
            return RefundReply(r, "00", "00");
        };

        var first = paid.App.RunAsync(sp => Refunds(sp).SubmitToProviderAsync(paid.RefundId));
        var second = paid.App.RunAsync(sp => Refunds(sp).SubmitToProviderAsync(paid.RefundId));
        var loser = await Task.WhenAny(first, second);
        await Assert.ThrowsAsync<ConflictException>(() => loser);
        gate.SetResult();

        var winner = loser == first ? second : first;
        Assert.Equal(PaymentRefundStatus.Completed, (await winner).Status);
        Assert.Single(Sent(paid.App, "refund"));
    }

    [Fact]
    public async Task Amount_above_the_refundable_amount_of_the_paid_transaction_is_refused_before_any_call()
    {
        var paid = await PaidAndCancelledAsync();
        await using var _ = paid.App;
        Reply(paid.App, r => RefundReply(r, "00", "00"));

        await using (var db = paid.App.CreateDbContext())
        {
            var refund = await db.PaymentRefunds.SingleAsync(x => x.Id == paid.RefundId);
            refund.Amount += 1m;
            refund.OtherAmount += 1m;
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<BadRequestException>(() => paid.App.RunAsync(sp => Refunds(sp).SubmitToProviderAsync(paid.RefundId)));
        Assert.Empty(paid.App.VnPayApi.Requests);
        Assert.Equal(PaymentRefundStatus.Approved, (await paid.App.RunAsync(sp => Refunds(sp).GetAsync(null, 50))).Single().Status);
    }

    [Fact]
    public async Task Partial_refunds_use_type_03_and_cannot_exceed_the_paid_amount_together()
    {
        var paid = await PaidAndCancelledAsync();
        await using var _ = paid.App;
        Reply(paid.App, r => RefundReply(r, "00", "00"));
        var total = paid.Order.TotalAmount;
        var part = decimal.Truncate(total / 2);

        // Tách nghĩa vụ thành 2 phần (vd. hai lần trả hàng): part + (total - part)
        await using (var db = paid.App.CreateDbContext())
        {
            var refund = await db.PaymentRefunds.SingleAsync(x => x.Id == paid.RefundId);
            refund.Amount = part;
            refund.ProductAmount = part;
            refund.ShippingAmount = 0m;
            refund.OtherAmount = 0m;
            db.PaymentRefunds.Add(new PaymentRefund
            {
                PaymentId = refund.PaymentId,
                OrderId = refund.OrderId,
                Amount = total - part + 1m,
                OtherAmount = total - part + 1m,
                Currency = refund.Currency,
                Reason = PaymentRefundReason.OrderCancelled,
                Status = PaymentRefundStatus.Approved,
                IdempotencyKey = "test:second-part",
                CreatedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var first = await paid.App.RunAsync(sp => Refunds(sp).SubmitToProviderAsync(paid.RefundId));
        Assert.Equal(PaymentRefundStatus.Completed, first.Status);
        Assert.Equal("03", Assert.Single(Sent(paid.App, "refund"))["vnp_TransactionType"]);
        Assert.Equal(PaymentStatus.PartiallyRefunded, (await PaymentAsync(paid)).Payment.PaymentStatus);

        // Phần thứ 2 vượt 1 đồng so với số còn lại → từ chối, không gọi cổng
        var secondId = (await paid.App.RunAsync(sp => Refunds(sp).GetAsync(PaymentRefundStatus.Approved, 50))).Single().Id;
        await Assert.ThrowsAsync<BadRequestException>(() => paid.App.RunAsync(sp => Refunds(sp).SubmitToProviderAsync(secondId)));
        Assert.Single(Sent(paid.App, "refund"));
    }

    [Fact]
    public async Task Refund_pointing_at_another_payments_transaction_is_refused()
    {
        var paid = await PaidAndCancelledAsync();
        await using var _ = paid.App;
        Reply(paid.App, r => RefundReply(r, "00", "00"));

        await using (var db = paid.App.CreateDbContext())
        {
            // Giao dịch đã thanh toán của một payment khác
            var other = await db.Payments.FirstAsync(x => x.Id != db.PaymentRefunds.Single(r => r.Id == paid.RefundId).PaymentId);
            var foreign = new PaymentTransaction
            {
                PaymentId = other.Id,
                Amount = 999999m,
                PaymentStatus = PaymentStatus.Paid,
                CreatedAt = DateTime.UtcNow
            };
            db.PaymentTransaction.Add(foreign);
            await db.SaveChangesAsync();

            var refund = await db.PaymentRefunds.SingleAsync(x => x.Id == paid.RefundId);
            refund.PaymentTransactionId = foreign.Id;
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<BadRequestException>(() => paid.App.RunAsync(sp => Refunds(sp).SubmitToProviderAsync(paid.RefundId)));
        Assert.Empty(paid.App.VnPayApi.Requests);
    }

    [Fact]
    public async Task Anonymous_ipn_after_cancellation_records_the_refund_obligation()
    {
        var app = new AppHarness();
        await using var _ = app;
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);
        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        var checkout = await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutMyCartAsync());
        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));
        var query = ParseQuery(placed.PaymentUrl!);
        await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().DeleteOrderByIdAsync(placed.OrderId));

        // IPN là server-to-server, không có người dùng (CurrentUserService ném lỗi khi đọc UserId)
        app.CurrentUser.Anonymous = true;
        Assert.Equal("00", await IpnAsync(app, query));

        await using var check = app.CreateDbContext();
        var refund = await check.PaymentRefunds.AsNoTracking().SingleAsync();
        Assert.Equal(PaymentRefundReason.PaymentAfterCancellation, refund.Reason);
        Assert.Null((await check.Set<PaymentRefundEvent>().AsNoTracking().SingleAsync()).ActorUserId);
    }

    // s15m: một lượt PaymentRefundReconcileWorker chỉ hỏi cổng các lệnh đã đến hạn, không bao giờ gửi lại lệnh hoàn
    [Fact]
    public async Task Reconcile_worker_checks_only_due_refunds_and_never_resends()
    {
        var paid = await PaidAndCancelledAsync();
        await using var _ = paid.App;
        Reply(paid.App, _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var submitted = await paid.App.RunAsync(sp => Refunds(sp).SubmitToProviderAsync(paid.RefundId));
        await using var scope = paid.App.CreateScope();
        PaymentRefundReconcileWorker Worker(DateTime now) => new(
            scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(), Options.Create(new UnpaidOrderOptions()),
            new FixedTimeProvider(now), NullLogger<PaymentRefundReconcileWorker>.Instance);

        Assert.Equal(0, await Worker(DateTime.UtcNow).RunOnceAsync(default));   // chưa đến hạn
        Assert.Empty(Sent(paid.App, "querydr"));

        var amount = ((long)(paid.Order.TotalAmount * 100)).ToString();
        Reply(paid.App, r => RefundReply(r, "00", "00"), r => QueryDrReply(r, "02", "00", amount));
        Assert.Equal(1, await Worker(submitted.NextProviderCheckAt!.Value).RunOnceAsync(default));

        await using (var db = paid.App.CreateDbContext())
            Assert.Equal(PaymentRefundStatus.Completed, (await db.PaymentRefunds.AsNoTracking().SingleAsync(x => x.Id == paid.RefundId)).Status);
        Assert.Equal(PaymentStatus.Refunded, (await PaymentAsync(paid)).Payment.PaymentStatus);
        Assert.Single(Sent(paid.App, "refund"));
        Assert.Single(Sent(paid.App, "querydr"));
        Assert.Equal(0, await Worker(DateTime.UtcNow.AddDays(1)).RunOnceAsync(default));   // xong rồi: không còn trong hàng đợi
    }

    // Mất kết nối khi gửi lệnh hoàn / khi đối soát: kết quả chưa rõ → giữ "đã gửi cổng" (không bao giờ thành thất bại),
    // không gửi lại, không hủy; đối soát lỗi không đổi gì
    [Fact]
    public async Task Network_errors_while_submitting_or_reconciling_never_fail_or_resend_the_refund()
    {
        var paid = await PaidAndCancelledAsync();
        await using var __ = paid.App;
        Reply(paid.App, _ => throw new HttpRequestException("connection reset"), _ => throw new HttpRequestException("timeout"));

        var submitted = await paid.App.RunAsync(sp => Refunds(sp).SubmitToProviderAsync(paid.RefundId));
        Assert.Equal(PaymentRefundStatus.SubmittedToProvider, submitted.Status);
        Assert.NotNull(submitted.ProviderRequestId);
        await Assert.ThrowsAsync<ConflictException>(() => paid.App.RunAsync(sp => Refunds(sp).CancelAsync(paid.RefundId, "mất kết nối")));

        var checkedOnce = await paid.App.RunAsync(sp => Refunds(sp).ReconcileWithProviderAsync(paid.RefundId));
        Assert.Equal((PaymentRefundStatus.SubmittedToProvider, submitted.ProviderRequestId), (checkedOnce.Status, checkedOnce.ProviderRequestId));
        Assert.Single(Sent(paid.App, "refund"));
        Assert.Equal(PaymentStatus.Paid, (await PaymentAsync(paid)).Payment.PaymentStatus);
    }
}
