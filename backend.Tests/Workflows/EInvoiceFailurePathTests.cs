using backend.Tests.Infrastructure;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace backend.Tests.Workflows;

// P5: đường lỗi phát hành hóa đơn điện tử: timeout HTTP không được kẹt hay chặn cả lô, DB hỏng sau khi đã phát hành không phát hành lần 2,
// hồ sơ tự chọn nhà cung cấp, hủy đua với phát hành, tạo tay đua với sự kiện.
public class EInvoiceFailurePathTests
{
    private const int AdminId = 1;
    private static readonly Dictionary<string, string?> FakeProvider = new() { ["EInvoice:Provider"] = "Fake" };

    private static ISalesInvoiceService Invoices(IServiceProvider sp) => sp.GetRequiredService<ISalesInvoiceService>();
    private static FakeEInvoiceProvider Fake(AppHarness app) => app.RunAsync(sp => Task.FromResult(sp.GetRequiredService<FakeEInvoiceProvider>())).Result;
    private static Task<int> ProcessAsync(AppHarness app, CancellationToken ct = default) => app.RunAsync(sp => Invoices(sp).ProcessDueAsync(ct));

    private static async Task<(AppHarness App, int OrderId)> DeliveredAsync(IDictionary<string, string?>? config = null)
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync(config ?? FakeProvider);
        app.ActAs(AdminId, "Admin");
        return (app, orderId);
    }

    private static async Task<(AppHarness App, int OrderId)> PendingAsync(IDictionary<string, string?>? config = null)
    {
        var (app, orderId) = await DeliveredAsync(config);
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        return (app, orderId);
    }

    private static async Task<SalesInvoice> InvoiceAsync(AppHarness app, int orderId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<SalesInvoice>().AsNoTracking().SingleAsync(x => x.OrderId == orderId);
    }

    private static async Task MakeDueAsync(AppHarness app, int orderId)
    {
        await using var db = app.CreateDbContext();
        var invoice = await db.Set<SalesInvoice>().SingleAsync(x => x.OrderId == orderId);
        invoice.NextAttemptAt = DateTime.UtcNow.AddMinutes(-1);
        if (invoice.LockedUntil != null)
            invoice.LockedUntil = DateTime.UtcNow.AddMinutes(-1);
        await db.SaveChangesAsync();
    }

    // Timeout của HttpClient là TaskCanceledException dù không ai hủy: phải tính là lỗi tạm thời (backoff), không làm dừng cả lô, không kẹt Issuing
    [Fact]
    public async Task A_provider_timeout_is_a_transient_failure_with_backoff_not_a_shutdown()
    {
        var (app, orderId) = await PendingAsync();
        await using var _ = app;
        var fake = Fake(app);
        fake.FailNextWith = () => new TaskCanceledException("HttpClient timeout");

        Assert.Equal(0, await ProcessAsync(app));

        var failed = await InvoiceAsync(app, orderId);
        Assert.Equal((SalesInvoiceStatus.Failed, 1, (DateTime?)null), (failed.Status, failed.Attempts, failed.LockedUntil));
        Assert.True(failed.NextAttemptAt > DateTime.UtcNow);
        Assert.Contains("timeout", failed.LastError);

        await MakeDueAsync(app, orderId);
        Assert.Equal(1, await ProcessAsync(app));
        Assert.Equal(SalesInvoiceStatus.Issued, (await InvoiceAsync(app, orderId)).Status);
    }

    [Fact]
    public async Task Timeouts_that_never_end_reach_the_accountant()
    {
        var (app, orderId) = await PendingAsync(new Dictionary<string, string?> { ["EInvoice:Provider"] = "Fake", ["EInvoice:MaxAttempts"] = "1" });
        await using var _ = app;
        Fake(app).FailNextWith = () => new TaskCanceledException("HttpClient timeout");

        await ProcessAsync(app);

        var invoice = await InvoiceAsync(app, orderId);
        Assert.Equal(SalesInvoiceStatus.Failed, invoice.Status);
        Assert.NotNull(invoice.ReviewRequiredAt);
    }

    // Ứng dụng đang tắt thật (token đã hủy): không ghi lỗi; khóa hết hạn thì đối soát theo mã tham chiếu
    [Fact]
    public async Task A_real_shutdown_stops_the_batch_and_the_claim_is_recovered_later()
    {
        var (app, orderId) = await PendingAsync();
        await using var _ = app;
        var fake = Fake(app);
        using var shutdown = new CancellationTokenSource();
        fake.FailNextWith = () =>
        {
            shutdown.Cancel();
            return new OperationCanceledException(shutdown.Token);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ProcessAsync(app, shutdown.Token));

        Assert.Equal(SalesInvoiceStatus.Issuing, (await InvoiceAsync(app, orderId)).Status);
        await MakeDueAsync(app, orderId);
        Assert.Equal(1, await ProcessAsync(app));
        Assert.Equal(SalesInvoiceStatus.Issued, (await InvoiceAsync(app, orderId)).Status);
    }

    // Nhà cung cấp đã phát hành nhưng DB hỏng: dòng giữ Issuing tới hết khóa; lần sau tra theo mã tham chiếu, không phát hành lần 2
    [Fact]
    public async Task A_database_failure_after_issuing_never_issues_a_second_invoice()
    {
        var (app, orderId) = await PendingAsync();
        await using var _ = app;
        var fake = Fake(app);
        app.SaveFailure.FailNextSave = true;

        await Record.ExceptionAsync(() => ProcessAsync(app));

        Assert.Equal(1, fake.IssueCalls);
        Assert.Equal(SalesInvoiceStatus.Issuing, (await InvoiceAsync(app, orderId)).Status);
        Assert.Equal(0, await ProcessAsync(app));   // khóa còn hiệu lực: không ai nhặt
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Invoices(sp).RetryAsync(InvoiceAsync(app, orderId).Result.Id)));

        await MakeDueAsync(app, orderId);
        Assert.Equal(1, await ProcessAsync(app));

        Assert.Equal(1, fake.IssueCalls);
        var issued = await InvoiceAsync(app, orderId);
        Assert.Equal(SalesInvoiceStatus.Issued, issued.Status);
        Assert.NotNull(issued.InvoiceNo);
    }

    // Hồ sơ phát hành tự chọn nhà cung cấp, cấu hình chung để trống: worker / phát hành lại vẫn chạy (trước đây worker bỏ qua cả lô)
    [Fact]
    public async Task A_profile_with_its_own_provider_is_issued_without_a_global_provider()
    {
        var (app, orderId) = await PendingAsync();
        await using var _ = app;
        await app.RunAsync(sp =>
        {
            sp.GetRequiredService<IOptions<EInvoiceOptions>>().Value.Provider = "";
            return Task.CompletedTask;
        });
        Assert.Equal(0, await ProcessAsync(app));   // chưa hồ sơ nào chọn: nằm chờ
        Assert.Equal(SalesInvoiceStatus.Pending, (await InvoiceAsync(app, orderId)).Status);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(async sp => await Invoices(sp).RetryAsync((await InvoiceAsync(app, orderId)).Id)));

        await using (var db = app.CreateDbContext())
        {
            db.Set<InvoiceIssuerProfile>().Add(new InvoiceIssuerProfile { ProviderCode = "Fake", SellerName = "Shop", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }

        Assert.Equal(1, await ProcessAsync(app));
        var issued = await InvoiceAsync(app, orderId);
        Assert.Equal((SalesInvoiceStatus.Issued, "Fake"), (issued.Status, issued.ProviderCode));
    }

    // Kế toán hủy đúng lúc worker phát hành xong: bên hủy thua (409), hóa đơn đã phát hành không bị ghi đè thành Cancelled
    [Fact]
    public async Task A_cancel_racing_the_issue_never_overwrites_an_issued_invoice()
    {
        var (app, orderId) = await PendingAsync();
        await using var _ = app;
        var id = (await InvoiceAsync(app, orderId)).Id;
        app.SaveFailure.BeforeNextSave = () => ProcessAsync(app);

        await Assert.ThrowsAnyAsync<Exception>(() => app.RunAsync(sp => Invoices(sp).CancelAsync(id, new ReasonInput(null, "nhầm"))));

        var state = await InvoiceAsync(app, orderId);
        Assert.Equal(SalesInvoiceStatus.Issued, state.Status);
        Assert.Null(state.CancelledAt);
        Assert.Empty(Fake(app).Cancelled);
    }

    // Kế toán tạo tay đúng lúc sự kiện cũng tạo: một hóa đơn, không lỗi 500 (unique OrderId)
    [Fact]
    public async Task Manual_creation_racing_the_event_handler_returns_the_one_invoice()
    {
        var (app, orderId) = await DeliveredAsync();
        await using var _ = app;
        app.SaveFailure.BeforeNextSave = () => app.RunAsync(sp => Invoices(sp).EnsureForOrderAsync(orderId, InvoiceTrigger.OrderDelivered));

        var created = await app.RunAsync(sp => Invoices(sp).CreateForOrderAsync(orderId));

        Assert.Equal(orderId, created.OrderId);
        await using var db = app.CreateDbContext();
        Assert.Equal(1, await db.Set<SalesInvoice>().CountAsync(x => x.OrderId == orderId));
    }
}
