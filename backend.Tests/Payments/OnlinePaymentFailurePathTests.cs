using System.Globalization;
using backend.Tests.Fakes;
using backend.Tests.Infrastructure;
using backend.Tests.Workflows;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace backend.Tests.Payments;

// P5: dùng DI/DB thật và VNPay HTTP giả; kiểm tiền không bị ghi lại khi callback xen vào lần lưu của đối soát.
public class OnlinePaymentFailurePathTests
{
    private static IOnlinePaymentService Online(IServiceProvider sp) => sp.GetRequiredService<IOnlinePaymentService>();

    private static List<KeyValuePair<string, string>> Signed(string txnRef, string amount)
    {
        var fields = new Dictionary<string, string>
        {
            ["vnp_TmnCode"] = "HARNESS1", ["vnp_TxnRef"] = txnRef, ["vnp_Amount"] = amount,
            ["vnp_ResponseCode"] = "00", ["vnp_TransactionStatus"] = "00", ["vnp_TransactionNo"] = "99009"
        };
        return fields.Append(new(VnPaySignature.SecureHashKey,
            VnPaySignature.Sign(VnPaySignature.BuildQuery(fields), AppHarness.VnPayTestSecret))).ToList();
    }

    private static string GatewayAmount(decimal amount) => (amount * 100).ToString("0", CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("paid")]
    [InlineData("another-customer")]
    [InlineData("cancelled")]
    [InlineData("expired")]
    [InlineData("below-minimum")]
    [InlineData("not-configured")]
    public async Task Rejected_order_links_create_no_transaction_or_gateway_call(string reason)
    {
        var placed = await UnpaidOrderQueryDrWorkflowTests.PlaceExpiredVnPayOrderAsync();
        await using var app = placed.App;
        await using (var db = app.CreateDbContext())
        {
            var order = await db.Orders.SingleAsync(x => x.Id == placed.OrderId);
            var payment = await db.Payments.SingleAsync(x => x.OrderId == placed.OrderId);
            if (reason != "expired") order.PaymentExpiresAt = DateTime.UtcNow.AddMinutes(10);
            if (reason == "paid") payment.PaymentStatus = PaymentStatus.Paid;
            if (reason == "cancelled") order.OrderFulfillmentStatus = OrderFulfillmentStatus.Cancelled;
            if (reason == "below-minimum") payment.Amount = 1_500m;
            await db.SaveChangesAsync();
        }
        if (reason == "another-customer") app.ActAs(4, "Customer");
        if (reason == "not-configured")
            await app.RunAsync(sp => { sp.GetRequiredService<IOptions<VnPayOptions>>().Value.HashSecret = ""; return Task.CompletedTask; });

        Func<Task> open = () => app.RunAsync(sp => Online(sp).CreatePaymentUrlAsync(placed.OrderId, "127.0.0.1"));
        if (reason == "another-customer") await Assert.ThrowsAsync<ForbiddenException>(open);
        else await Assert.ThrowsAsync<BadRequestException>(open);

        await using var after = app.CreateDbContext();
        Assert.Equal(placed.TxnRef, Assert.Single(await after.PaymentTransaction.ToListAsync()).Id);
        Assert.Empty(await after.PaymentRefunds.ToListAsync());
        Assert.Empty(app.VnPayApi.Requests);
    }

    [Fact]
    public async Task A_missing_gateway_configuration_defers_expiry_and_does_not_discard_pending_money()
    {
        var placed = await UnpaidOrderQueryDrWorkflowTests.PlaceExpiredVnPayOrderAsync();
        await using var app = placed.App;
        await app.RunAsync(sp => { sp.GetRequiredService<IOptions<VnPayOptions>>().Value.HashSecret = ""; return Task.CompletedTask; });

        var result = await app.RunAsync(sp => Online(sp).ReconcileBeforeExpiryAsync(placed.OrderId, DateTime.UtcNow));
        Assert.Equal(PaymentReconcileOutcome.Unknown, result.Outcome);
        Assert.Contains("not configured", result.Reason);
        Assert.Equal(PaymentCallbackOutcome.NotConfigured,
            await app.RunAsync(sp => Online(sp).HandleCallbackAsync("VNPAY", Signed(placed.TxnRef.ToString(), placed.VnpAmount))));
        await using var db = app.CreateDbContext();
        Assert.Equal(PaymentStatus.Pending, (await db.Payments.SingleAsync(x => x.OrderId == placed.OrderId)).PaymentStatus);
        Assert.Equal(PaymentStatus.Pending, (await db.PaymentTransaction.SingleAsync(x => x.Id == placed.TxnRef)).PaymentStatus);
        Assert.Empty(await db.PaymentRefunds.ToListAsync());
        Assert.Empty(app.VnPayApi.Requests);
    }

    [Fact]
    public async Task A_signed_return_for_another_payment_provider_reveals_no_order_and_cannot_pay_it()
    {
        var placed = await UnpaidOrderQueryDrWorkflowTests.PlaceExpiredVnPayOrderAsync();
        await using var app = placed.App;
        await using (var db = app.CreateDbContext())
        {
            (await db.Payments.SingleAsync(x => x.OrderId == placed.OrderId)).PaymentMethodId = 1; // COD trong fixture
            await db.SaveChangesAsync();
        }
        var signed = Signed(placed.TxnRef.ToString(), placed.VnpAmount);
        Assert.Equal(PaymentCallbackOutcome.TransactionNotFound,
            await app.RunAsync(sp => Online(sp).HandleCallbackAsync("VNPAY", signed)));
        var result = await app.RunAsync(sp => Online(sp).GetReturnStatusAsync("VNPAY", signed));
        Assert.True(result.IsSignatureValid);
        Assert.Null(result.OrderId);
        Assert.Null(result.AfterSaleId);
        Assert.Null(result.PaymentStatus);
        await using var after = app.CreateDbContext();
        Assert.Equal(PaymentStatus.Pending, (await after.Payments.SingleAsync(x => x.OrderId == placed.OrderId)).PaymentStatus);
        Assert.Empty(await after.PaymentRefunds.ToListAsync());
    }

    [Theory]
    [InlineData("invalid-reference")]
    [InlineData("2147483647")]
    public async Task A_signed_callback_without_a_known_transaction_exposes_no_payment(string txnRef)
    {
        await using var app = new AppHarness();
        var signed = Signed(txnRef, "1000000");
        Assert.Equal(PaymentCallbackOutcome.TransactionNotFound,
            await app.RunAsync(sp => Online(sp).HandleCallbackAsync("VNPAY", signed)));
        var result = await app.RunAsync(sp => Online(sp).GetReturnStatusAsync("VNPAY", signed));
        Assert.True(result.IsSignatureValid);
        Assert.Null(result.OrderId);
        Assert.Null(result.PaymentStatus);
    }

    [Fact]
    public async Task A_valid_return_reads_the_database_and_only_the_callback_records_the_money()
    {
        var placed = await UnpaidOrderQueryDrWorkflowTests.PlaceExpiredVnPayOrderAsync();
        await using var app = placed.App;
        var signed = Signed(placed.TxnRef.ToString(), placed.VnpAmount);
        var before = await app.RunAsync(sp => Online(sp).GetReturnStatusAsync("VNPAY", signed));
        Assert.True(before.IsSignatureValid);
        Assert.Equal(placed.OrderId, before.OrderId);
        Assert.Equal(PaymentStatus.Pending, before.PaymentStatus);
        await using (var db = app.CreateDbContext())
        {
            Assert.Equal(PaymentStatus.Pending, (await db.PaymentTransaction.SingleAsync(x => x.Id == placed.TxnRef)).PaymentStatus);
            Assert.Null((await db.Payments.SingleAsync(x => x.OrderId == placed.OrderId)).PaidAt);
        }

        Assert.Equal(PaymentCallbackOutcome.Confirmed,
            await app.RunAsync(sp => Online(sp).HandleCallbackAsync("VNPAY", signed)));
        var after = await app.RunAsync(sp => Online(sp).GetReturnStatusAsync("VNPAY", signed));
        Assert.Equal(PaymentStatus.Paid, after.PaymentStatus);
        Assert.Equal(placed.OrderId, after.OrderId);
        await using var saved = app.CreateDbContext();
        Assert.Single(await saved.PaymentTransaction.Where(x => x.PaymentStatus == PaymentStatus.Paid).ToListAsync());
        Assert.Empty(await saved.PaymentRefunds.ToListAsync());
        Assert.Empty(app.VnPayApi.Requests);
    }

    [Theory]
    [InlineData("paid")]
    [InlineData("not-paid")]
    [InlineData("unknown")]
    public async Task A_callback_committing_at_reconcile_save_wins_without_duplicate_money(string queryResult)
    {
        var due = await AfterSalePaymentReconcileTests.PricierExchangeAwaitingPaymentAsync();
        await using var app = due.App;
        var txnRef = await AfterSalePaymentReconcileTests.OpenLinkAsync(due);
        await using (var db = app.CreateDbContext())
        {
            (await db.PaymentTransaction.SingleAsync(x => x.Id == txnRef)).CreatedAt = DateTime.UtcNow.AddMinutes(-30);
            await db.SaveChangesAsync();
        }
        if (queryResult != "unknown")
            app.VnPayApi.Reply(request => FakeVnPayApiHandler.Json(FakeVnPayApiHandler.QueryDrResult(
                request, AppHarness.VnPayTestSecret, queryResult == "paid" ? "00" : "91", "00", GatewayAmount(due.Amount))));

        var hookRan = false;
        app.SaveFailure.BeforeNextSave = async () =>
        {
            hookRan = true;
            Assert.Equal(PaymentCallbackOutcome.Confirmed, await app.RunAsync(sp => Online(sp).HandleCallbackAsync(
                "VNPAY", Signed(txnRef.ToString(), GatewayAmount(due.Amount)))));
        };
        var result = await app.RunAsync(sp => Online(sp).ReconcileAfterSalePaymentAsync(due.PaymentId, DateTime.UtcNow));
        Assert.True(hookRan);
        Assert.Equal(queryResult == "unknown" ? PaymentReconcileOutcome.Unknown : PaymentReconcileOutcome.Paid, result.Outcome);

        var repeated = await app.RunAsync(sp => Online(sp).ReconcileAfterSalePaymentAsync(due.PaymentId, DateTime.UtcNow));
        Assert.Equal(PaymentReconcileOutcome.Paid, repeated.Outcome);
        Assert.Single(app.VnPayApi.Requests);
        await using var after = app.CreateDbContext();
        var payment = await after.Payments.SingleAsync(x => x.Id == due.PaymentId);
        Assert.Equal(PaymentStatus.Paid, payment.PaymentStatus);
        Assert.Equal("99009", payment.ProviderTransactionId);
        Assert.Equal(0, payment.ReconcileAttempts);
        Assert.Null(payment.NextReconcileAt);
        Assert.Equal(PaymentStatus.Paid, (await after.PaymentTransaction.SingleAsync(x => x.Id == txnRef)).PaymentStatus);
        Assert.Empty(await after.PaymentRefunds.Where(x => x.PaymentId == due.PaymentId).ToListAsync());
        Assert.Equal(PaymentStatus.Paid, (await after.Orders.SingleAsync(x => x.Id == due.OrderId)).PaymentStatus);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reopening_an_expired_after_sale_link_reconciles_before_creating_another(bool paid)
    {
        var due = await AfterSalePaymentReconcileTests.PricierExchangeAwaitingPaymentAsync();
        await using var app = due.App;
        var txnRef = await AfterSalePaymentReconcileTests.OpenLinkAsync(due);
        await using (var db = app.CreateDbContext())
        {
            (await db.PaymentTransaction.SingleAsync(x => x.Id == txnRef)).CreatedAt = DateTime.UtcNow.AddMinutes(-30);
            await db.SaveChangesAsync();
        }
        app.VnPayApi.Reply(request => FakeVnPayApiHandler.Json(FakeVnPayApiHandler.QueryDrResult(
            request, AppHarness.VnPayTestSecret, paid ? "00" : "91", "00", GatewayAmount(due.Amount))));
        app.ActAs(3, "Customer");
        Func<Task<string>> reopen = () => app.RunAsync(sp => Online(sp).CreateAfterSalePaymentUrlAsync(due.AfterSaleId, "127.0.0.1"));
        if (paid) await Assert.ThrowsAsync<BadRequestException>(reopen);
        else Assert.Contains("vnp_TxnRef=", await reopen());

        await using var after = app.CreateDbContext();
        var transactions = await after.PaymentTransaction.Where(x => x.PaymentId == due.PaymentId).OrderBy(x => x.Id).ToListAsync();
        Assert.Equal(paid ? 1 : 2, transactions.Count);
        Assert.Equal(paid ? PaymentStatus.Paid : PaymentStatus.Failed, transactions[0].PaymentStatus);
        if (!paid) Assert.Equal(PaymentStatus.Pending, transactions[1].PaymentStatus);
        Assert.Empty(await after.PaymentRefunds.Where(x => x.PaymentId == due.PaymentId).ToListAsync());
        Assert.Single(app.VnPayApi.Requests);
    }
}
