using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// P6 hóa đơn điện tử (quyết định user §12.7–12.8): lập khi giao thành công (một luật), phát hành tự động qua nhà cung cấp
// (giả), idempotent theo đơn / mã tham chiếu, retry + backoff, lỗi dữ liệu → kế toán, hủy, điều chỉnh khi hoàn tiền sau phát hành.
public class SalesInvoiceWorkflowTests
{
    private static readonly Dictionary<string, string?> FakeProvider = new() { ["EInvoice:Provider"] = "Fake" };

    private static ISalesInvoiceService Invoices(IServiceProvider sp) => sp.GetRequiredService<ISalesInvoiceService>();
    private static FakeEInvoiceProvider Fake(AppHarness app) => app.RunAsync(sp => Task.FromResult(sp.GetRequiredService<FakeEInvoiceProvider>())).Result;

    private static Task DispatchEventsAsync(AppHarness app) =>
        app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());

    private static async Task<SalesInvoice> InvoiceAsync(AppHarness app, int orderId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<SalesInvoice>().SingleAsync(x => x.OrderId == orderId);
    }

    [Fact]
    public void Rules_split_vat_from_gross_prices_and_fix_the_timing()
    {
        Assert.Equal(new SalesInvoiceAmounts(1_100_000, 1_000_000, 100_000), SalesInvoiceRules.SplitVat(1_100_000, 10, 0));
        Assert.Equal(new SalesInvoiceAmounts(108, 100, 8), SalesInvoiceRules.SplitVat(108, 8, 0));
        var odd = SalesInvoiceRules.SplitVat(99_999, 10, 0);
        Assert.Equal(99_999, odd.BeforeTax + odd.Tax);   // cộng lại đúng tổng
        Assert.Equal(new SalesInvoiceAmounts(5, 5, 0), SalesInvoiceRules.SplitVat(5, 0, 0));

        Assert.True(SalesInvoiceTimingRules.IsDue(OrderFulfillmentStatus.Delivered));
        Assert.True(SalesInvoiceTimingRules.IsDue(OrderFulfillmentStatus.Completed));
        Assert.False(SalesInvoiceTimingRules.IsDue(OrderFulfillmentStatus.InTransit));
        Assert.False(SalesInvoiceTimingRules.IsDue(OrderFulfillmentStatus.PartiallyDelivered));
        Assert.False(SalesInvoiceTimingRules.IsDue(OrderFulfillmentStatus.Cancelled));

        var now = new DateTime(2026, 10, 22, 0, 0, 0, DateTimeKind.Utc);
        Assert.Equal(now.AddMinutes(1), SalesInvoiceRules.NextAttempt(now, 1));
        Assert.Equal(now.AddMinutes(60), SalesInvoiceRules.NextAttempt(now, 20));
    }

    [Fact]
    public async Task Delivered_order_gets_one_invoice_issued_automatically_and_the_customer_sees_it()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync(FakeProvider);
        await using var _ = app;
        await DispatchEventsAsync(app);
        await app.RunAsync(sp => Invoices(sp).EnsureForOrderAsync(orderId, InvoiceTrigger.OrderDelivered));   // sự kiện tới lần 2

        var pending = await InvoiceAsync(app, orderId);
        Assert.Equal((SalesInvoiceStatus.Pending, $"ORDER-{orderId}", 10m), (pending.Status, pending.Reference, pending.VatRatePercent!.Value));
        decimal orderTotal;
        int customerId;
        await using (var db = app.CreateDbContext())
        {
            var order = await db.Set<es.Order>().SingleAsync(x => x.Id == orderId);
            (orderTotal, customerId) = (order.TotalAmount, order.UserID!.Value);
        }
        Assert.Equal(orderTotal, pending.TotalAmount);
        Assert.Equal(pending.TotalAmount, pending.AmountBeforeTax + pending.TaxAmount);

        Assert.Equal(1, await app.RunAsync(sp => Invoices(sp).ProcessDueAsync()));
        Assert.Equal(0, await app.RunAsync(sp => Invoices(sp).ProcessDueAsync()));
        var issued = await InvoiceAsync(app, orderId);
        Assert.Equal((SalesInvoiceStatus.Issued, "Fake", 1), (issued.Status, issued.ProviderCode, issued.Attempts));
        Assert.False(string.IsNullOrEmpty(issued.InvoiceNo));
        Assert.Equal(1, Fake(app).IssueCalls);

        // Khách xem hóa đơn của mình; khách khác 404; khách được thông báo
        app.ActAs(customerId, "Customer");
        var mine = await app.RunAsync(sp => Invoices(sp).GetForMyOrderAsync(orderId));
        Assert.Equal((issued.InvoiceNo, issued.LookupCode), (mine.InvoiceNo, mine.LookupCode));
        app.ActAs(customerId + 100, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Invoices(sp).GetForMyOrderAsync(orderId)));
        await DispatchEventsAsync(app);
        await using (var db = app.CreateDbContext())
            Assert.True(await db.Set<Notification>().AnyAsync(x => x.NotificationType == NotificationTypes.SalesInvoiceIssued));

        // Hoàn tiền sau khi phát hành → cờ điều chỉnh + Admin thấy trong danh sách cần xử lý
        await new SalesInvoiceRefundCompletedHandler(app.CreateScope().ServiceProvider.GetRequiredService<ISalesInvoiceService>())
            .HandleAsync(new RefundStatusChanged(77, orderId, PaymentRefundStatus.Approved, PaymentRefundStatus.Completed, 1000, "VND"), default);
        app.ActAs(1, "Admin");
        var attention = await app.RunAsync(sp => Invoices(sp).QueryAsync(new SalesInvoiceQueryDto { NeedsAttention = true }));
        Assert.NotNull(Assert.Single(attention.Items).AdjustmentRequiredAt);

        // Hủy: cần lý do, hủy trên nhà cung cấp
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Invoices(sp).CancelAsync(issued.Id, " ")));
        var cancelled = await app.RunAsync(sp => Invoices(sp).CancelAsync(issued.Id, "Lập sai thông tin người mua"));
        Assert.Equal(SalesInvoiceStatus.Cancelled, cancelled.Status);
        Assert.Contains(issued.InvoiceNo!, Fake(app).Cancelled);
    }

    [Fact]
    public async Task Transient_errors_back_off_and_retry_reconciles_by_reference_without_a_second_invoice()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync(FakeProvider);
        await using var _ = app;
        await DispatchEventsAsync(app);
        var fake = Fake(app);

        fake.FailNextTransient = 1;
        Assert.Equal(0, await app.RunAsync(sp => Invoices(sp).ProcessDueAsync()));
        var failed = await InvoiceAsync(app, orderId);
        Assert.Equal((SalesInvoiceStatus.Failed, 1), (failed.Status, failed.Attempts));
        Assert.True(failed.NextAttemptAt > DateTime.UtcNow);
        Assert.Null(failed.ReviewRequiredAt);
        Assert.Equal(0, await app.RunAsync(sp => Invoices(sp).ProcessDueAsync()));   // chưa tới hạn thử lại

        // Nhà cung cấp thực ra đã phát hành (vd. mất phản hồi): thử lại tra theo mã tham chiếu, không phát hành lần 2
        var already = await fake.IssueAsync(new EInvoiceIssueRequest(failed.Reference, "VND", 1, 1, 0, 0, InvoiceBuyerType.Individual, "x", null, null, null, []), default);
        var callsBefore = fake.IssueCalls;
        app.ActAs(1, "Admin");
        var retried = await app.RunAsync(sp => Invoices(sp).RetryAsync(failed.Id));
        Assert.Equal((SalesInvoiceStatus.Issued, already.InvoiceNo, 2), (retried.Status, retried.InvoiceNo, retried.Attempts));
        Assert.Equal(callsBefore, fake.IssueCalls);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Invoices(sp).RetryAsync(failed.Id)));   // đã phát hành
    }

    [Fact]
    public async Task Rejected_data_and_exhausted_attempts_go_to_the_accountant()
    {
        var config = new Dictionary<string, string?>(FakeProvider) { ["EInvoice:MaxAttempts"] = "2" };
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync(config);
        await using var _ = app;
        await DispatchEventsAsync(app);
        var fake = Fake(app);

        fake.RejectNext = true;
        await app.RunAsync(sp => Invoices(sp).ProcessDueAsync());
        var rejected = await InvoiceAsync(app, orderId);
        Assert.NotNull(rejected.ReviewRequiredAt);
        Assert.Contains("MST", rejected.LastError);
        Assert.Equal(0, await app.RunAsync(sp => Invoices(sp).ProcessDueAsync()));   // không tự thử lại lỗi dữ liệu
        await DispatchEventsAsync(app);
        await using (var db = app.CreateDbContext())
            Assert.True(await db.Set<Notification>().AnyAsync(x => x.NotificationType == NotificationTypes.SalesInvoiceReviewRequired));

        // Kế toán sửa xong, thử lại: lỗi tạm thời ở lần thử thứ 2 = hết lượt → lại cần xem; lần sau thành công
        app.ActAs(1, "Admin");
        fake.FailNextTransient = 1;
        var exhausted = await app.RunAsync(sp => Invoices(sp).RetryAsync(rejected.Id));
        Assert.Equal((SalesInvoiceStatus.Failed, 2), (exhausted.Status, exhausted.Attempts));
        Assert.NotNull(exhausted.ReviewRequiredAt);
        Assert.Equal(SalesInvoiceStatus.Issued, (await app.RunAsync(sp => Invoices(sp).RetryAsync(rejected.Id))).Status);
    }

    [Fact]
    public async Task Without_a_provider_invoices_wait_and_manual_creation_follows_the_timing_rule()
    {
        // appsettings.Development.json bật Fake → tắt tường minh
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync(new Dictionary<string, string?> { ["EInvoice:Provider"] = "" });
        await using var _ = app;
        await DispatchEventsAsync(app);
        Assert.Equal(0, await app.RunAsync(sp => Invoices(sp).ProcessDueAsync()));
        var waiting = await InvoiceAsync(app, orderId);
        Assert.Equal((SalesInvoiceStatus.Pending, 0), (waiting.Status, waiting.Attempts));
        app.ActAs(1, "Admin");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Invoices(sp).RetryAsync(waiting.Id)));
        // Hủy hóa đơn chưa phát hành: không gọi nhà cung cấp
        Assert.Equal(SalesInvoiceStatus.Cancelled, (await app.RunAsync(sp => Invoices(sp).CancelAsync(waiting.Id, "Đơn xuất hóa đơn ngoài hệ thống"))).Status);

        // Đơn chưa giao: tạo tay bị chặn
        var (packingApp, packingOrderId, _) = await LabelPurchaseIdempotencyTests.ReadyForPackingAsync();
        await using var __ = packingApp;
        packingApp.ActAs(1, "Admin");
        await Assert.ThrowsAsync<BadRequestException>(() => packingApp.RunAsync(sp => Invoices(sp).CreateForOrderAsync(packingOrderId)));
        await Assert.ThrowsAsync<NotFoundException>(() => packingApp.RunAsync(sp => Invoices(sp).CreateForOrderAsync(999999)));
    }

    [Fact]
    public void Fake_provider_is_refused_outside_development()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["EInvoice:Provider"] = "Fake", ["environment"] = "Production", ["Jwt:Key"] = "test-key-test-key-test-key-test-key-1234" }).Build();
        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddApplicationServices(configuration));
        Assert.Contains("Development", error.Message);

        var unknown = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["EInvoice:Provider"] = "Viettel" }).Build();
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddApplicationServices(unknown));
    }
}
