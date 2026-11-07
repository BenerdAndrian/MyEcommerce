using backend.Tests.Infrastructure;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// E5 (user 2026-10-27): hóa đơn điều chỉnh / thay thế lập tự động qua adapter; lỗi → xử lý tay có theo dõi và nhắc.
// Luồng thật: bán tại quầy → hóa đơn phát hành (Fake) → quản lý hủy đơn trong ca (hoàn tiền mặt Completed) → điều chỉnh.
public class SalesInvoiceAdjustmentTests
{
    private const int AdminId = 1;
    private static readonly Dictionary<string, string?> FakeProvider = new() { ["EInvoice:Provider"] = "Fake" };

    private static ISalesInvoiceAdjustmentService Adjustments(IServiceProvider sp) => sp.GetRequiredService<ISalesInvoiceAdjustmentService>();
    private static Task DispatchAsync(AppHarness app) => app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
    private static FakeEInvoiceProvider Fake(AppHarness app) => app.RunAsync(sp => Task.FromResult(sp.GetRequiredService<FakeEInvoiceProvider>())).Result;

    // Bán 1 món tại quầy, hóa đơn đã phát hành; trả (orderId, invoiceId, managerId)
    private static async Task<(int OrderId, int InvoiceId, int Manager)> IssuedCounterSaleAsync(AppHarness app)
    {
        var (shiftId, storeId, cashier) = await InvoiceIssuerWorkflowTests.CounterAsync(app);
        int manager;
        await using (var db = app.CreateDbContext())
        {
            var customerRole = await db.Set<Role>().SingleAsync(x => x.RoleName == "Customer");
            var user = new User
            {
                UserName = "adj_manager", Email = "adj_manager@example.com", HashedPassword = "!", RoleID = customerRole.Id,
                EmailConfirmedAt = DateTime.UtcNow, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
            };
            db.Add(user);
            await db.SaveChangesAsync();
            db.Add(new UserRole { UserId = user.Id, RoleId = (await db.Set<Role>().SingleAsync(x => x.RoleName == "StoreManager")).Id, CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
            manager = user.Id;
        }
        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IStoreService>().AssignAsync(manager, storeId));

        app.ActAs(cashier, "Customer", "Cashier");
        var receipt = await app.RunAsync(sp => sp.GetRequiredService<IPosSaleService>().SellAsync(shiftId, new PosSaleRequestDto
        {
            IdempotencyKey = "adj-sale", PaymentMethod = PaymentMethodType.Cash, Lines = [new PosSaleLineDto { ProductVariantId = 5, Quantity = 2 }]
        }));
        await DispatchAsync(app);
        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<ISalesInvoiceService>().ProcessDueAsync());
        await using var check = app.CreateDbContext();
        var invoice = await check.Set<SalesInvoice>().AsNoTracking().SingleAsync(x => x.OrderId == receipt.OrderId);
        Assert.Equal(SalesInvoiceStatus.Issued, invoice.Status);
        return (receipt.OrderId, invoice.Id, manager);
    }

    private static async Task CancelSaleAsync(AppHarness app, int orderId, int manager)
    {
        app.ActAs(manager, "Customer", "StoreManager");
        await app.RunAsync(sp => sp.GetRequiredService<IPosSaleService>().CancelAsync(orderId, new PosCancelSaleDto { Reason = "Khách trả ngay" }));
        await DispatchAsync(app);   // RefundStatusChanged → điều chỉnh
        await DispatchAsync(app);   // sự kiện tới lần 2 không lập điều chỉnh thứ 2
        app.ActAs(AdminId, "Admin");
    }

    private static async Task<SalesInvoiceAdjustment> AdjustmentAsync(AppHarness app, int invoiceId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<SalesInvoiceAdjustment>().AsNoTracking().SingleAsync(x => x.SalesInvoiceId == invoiceId);
    }

    [Fact]
    public async Task Refund_after_issue_creates_one_adjustment_issued_automatically_through_the_adapter()
    {
        await using var app = new AppHarness(FakeProvider);
        var (orderId, invoiceId, manager) = await IssuedCounterSaleAsync(app);
        await CancelSaleAsync(app, orderId, manager);

        var pending = await AdjustmentAsync(app, invoiceId);
        Assert.Equal((SalesInvoiceAdjustmentKind.Adjustment, SalesInvoiceAdjustmentStatus.Pending), (pending.Kind, pending.Status));
        await using (var db = app.CreateDbContext())
        {
            var invoice = await db.Set<SalesInvoice>().AsNoTracking().SingleAsync(x => x.Id == invoiceId);
            Assert.Equal(-invoice.TotalAmount, pending.TotalAmount);   // hoàn hết → đảo mọi dòng hàng
            Assert.Equal(-invoice.TaxAmount, pending.TaxAmount);
        }

        // Khách xem hóa đơn của đơn mình: bản điều chỉnh chưa phát hành thì chưa hiện (2026-11-07)
        const int customerId = 3;
        await using (var db = app.CreateDbContext())
        {
            (await db.Set<es.Order>().SingleAsync(x => x.Id == orderId)).UserID = customerId;
            await db.SaveChangesAsync();
        }
        app.ActAs(customerId, "Customer");
        Assert.Empty((await app.RunAsync(sp => sp.GetRequiredService<ISalesInvoiceService>().GetForMyOrderAsync(orderId))).Adjustments);

        Assert.Equal(1, await app.RunAsync(sp => Adjustments(sp).ProcessDueAsync()));
        var issued = await AdjustmentAsync(app, invoiceId);
        Assert.Equal(SalesInvoiceAdjustmentStatus.Issued, issued.Status);
        var shown = Assert.Single((await app.RunAsync(sp => sp.GetRequiredService<ISalesInvoiceService>().GetForMyOrderAsync(orderId))).Adjustments);
        Assert.Equal((SalesInvoiceAdjustmentKind.Adjustment, issued.InvoiceNo, issued.TotalAmount), (shown.Kind, shown.InvoiceNo, shown.TotalAmount));
        var request = Assert.Single(Fake(app).Adjustments);
        Assert.Equal((issued.Reference, SalesInvoiceAdjustmentKind.Adjustment), (request.Reference, request.Kind));
        Assert.False(string.IsNullOrEmpty(request.OriginalInvoiceNo));
        Assert.Equal(0, await app.RunAsync(sp => Adjustments(sp).ProcessDueAsync()));
    }

    [Fact]
    public async Task Provider_rejection_moves_to_tracked_manual_handling_with_reminders_until_resolved()
    {
        await using var app = new AppHarness(FakeProvider);
        var (orderId, invoiceId, manager) = await IssuedCounterSaleAsync(app);
        await CancelSaleAsync(app, orderId, manager);
        Fake(app).RejectNextAdjustment = true;

        Assert.Equal(0, await app.RunAsync(sp => Adjustments(sp).ProcessDueAsync()));
        var manual = await AdjustmentAsync(app, invoiceId);
        Assert.Equal(SalesInvoiceAdjustmentStatus.ManualRequired, manual.Status);
        Assert.Contains("không cho điều chỉnh", manual.LastError);
        Assert.Single(await app.RunAsync(sp => Adjustments(sp).GetAsync(null, manualOnly: true)));
        var attention = await app.RunAsync(sp => sp.GetRequiredService<ISalesInvoiceService>().QueryAsync(new SalesInvoiceQueryDto { NeedsAttention = true }));
        Assert.NotNull(Assert.Single(attention.Items).AdjustmentRequiredAt);
        await DispatchAsync(app);
        await using (var db = app.CreateDbContext())
            Assert.Single(await db.Set<Notification>().Where(x => x.NotificationType == NotificationTypes.SalesInvoiceAdjustmentRequired).ToListAsync());

        // Chưa tới hạn nhắc → không nhắc; quá 24 giờ (mặc định) → nhắc lần 1, chạy lại ngay không nhắc trùng
        await app.RunAsync(sp => Adjustments(sp).ProcessDueAsync());
        Assert.Equal(0, (await AdjustmentAsync(app, invoiceId)).ReminderCount);
        await using (var db = app.CreateDbContext())
            await db.Set<SalesInvoiceAdjustment>().Where(x => x.Id == manual.Id)
                .ExecuteUpdateAsync(x => x.SetProperty(a => a.ManualRequiredAt, DateTime.UtcNow.AddHours(-25)));
        await app.RunAsync(sp => Adjustments(sp).ProcessDueAsync());
        await app.RunAsync(sp => Adjustments(sp).ProcessDueAsync());
        Assert.Equal(1, (await AdjustmentAsync(app, invoiceId)).ReminderCount);
        await DispatchAsync(app);
        await using (var db = app.CreateDbContext())
            Assert.Equal(2, await db.Set<Notification>().CountAsync(x => x.NotificationType == NotificationTypes.SalesInvoiceAdjustmentRequired));

        // Kế toán làm trên cổng nhà cung cấp rồi ghi số → đóng việc, hết cờ cần xử lý; ghi lần 2 → 409
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Adjustments(sp).ResolveManuallyAsync(manual.Id, new ResolveAdjustmentDto())));
        var done = await app.RunAsync(sp => Adjustments(sp).ResolveManuallyAsync(manual.Id, new ResolveAdjustmentDto { InvoiceNo = "0000123", Note = "Lập trên cổng" }));
        Assert.Equal((SalesInvoiceAdjustmentStatus.ManualDone, "0000123"), (done.Status, done.InvoiceNo));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Adjustments(sp).ResolveManuallyAsync(manual.Id, new ResolveAdjustmentDto { InvoiceNo = "x" })));
        await using (var db = app.CreateDbContext())
            Assert.Null((await db.Set<SalesInvoice>().AsNoTracking().SingleAsync(x => x.Id == invoiceId)).AdjustmentRequiredAt);
    }

    [Fact]
    public async Task Provider_without_adjustment_api_goes_straight_to_manual_and_retry_is_possible()
    {
        var misa = new InvoiceIssuerWorkflowTests.NamedProvider("MISA");
        await using var app = AppHarness.WithServices(FakeProvider, services => services.AddSingleton<IEInvoiceProvider>(misa));
        var (orderId, invoiceId, manager) = await IssuedCounterSaleAsync(app);
        // Hóa đơn gốc coi như phát hành bởi nhà cung cấp chưa có API điều chỉnh
        await using (var db = app.CreateDbContext())
            await db.Set<SalesInvoice>().Where(x => x.Id == invoiceId).ExecuteUpdateAsync(x => x.SetProperty(i => i.ProviderCode, "MISA"));
        await CancelSaleAsync(app, orderId, manager);

        await app.RunAsync(sp => Adjustments(sp).ProcessDueAsync());
        var manual = await AdjustmentAsync(app, invoiceId);
        Assert.Equal(SalesInvoiceAdjustmentStatus.ManualRequired, manual.Status);
        Assert.Contains("chưa hỗ trợ", manual.LastError);
        Assert.Equal(1, manual.Attempts);   // không thử lại vô ích

        var retried = await app.RunAsync(sp => Adjustments(sp).RetryAsync(manual.Id));
        Assert.Equal(SalesInvoiceAdjustmentStatus.ManualRequired, retried.Status);
    }

    [Fact]
    public async Task Replacement_with_a_corrected_buyer_is_issued_and_the_original_is_marked_replaced()
    {
        await using var app = new AppHarness(FakeProvider);
        var (_, invoiceId, _) = await IssuedCounterSaleAsync(app);
        var buyer = new InvoiceBuyerDto { BuyerType = InvoiceBuyerType.Company, Name = "Công ty ABC", TaxCode = "0101234567", Address = "Hà Nội" };

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Adjustments(sp).RequestReplacementAsync(invoiceId, new RequestReplacementDto { Buyer = buyer })));
        var replacement = await app.RunAsync(sp => Adjustments(sp).RequestReplacementAsync(invoiceId, new RequestReplacementDto { Reason = "Sai người mua", Buyer = buyer }));
        Assert.Equal((SalesInvoiceAdjustmentKind.Replacement, SalesInvoiceAdjustmentStatus.Issued), (replacement.Kind, replacement.Status));
        var request = Assert.Single(Fake(app).Adjustments);
        Assert.Equal(("Công ty ABC", "0101234567"), (request.BuyerName, request.BuyerTaxCode));

        await using (var db = app.CreateDbContext())
        {
            var original = await db.Set<SalesInvoice>().AsNoTracking().SingleAsync(x => x.Id == invoiceId);
            Assert.Equal(SalesInvoiceStatus.Cancelled, original.Status);
            Assert.Contains(replacement.InvoiceNo!, original.CancelReason);
        }
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Adjustments(sp).RequestReplacementAsync(invoiceId, new RequestReplacementDto { Reason = "lần 2" })));
    }

    [Fact]
    public void Adjustment_rules()
    {
        List<SalesInvoiceLine> original =
        [
            new("Áo", "SKU-A", 2, 200_000, false, 8, false, 185_185, 14_815, "VAT8"),
            new("Quần", "SKU-B", 1, 110_000, false, 10, false, 100_000, 10_000, null),
            new(SalesInvoiceRules.ShippingLineName, null, 1, 30_000, false, 10, false, 27_273, 2_727, null)
        ];
        var fallback = TaxRate.Default(10);

        // Trả 1 áo: dòng âm theo thuế suất 8 % của dòng gốc
        var one = Assert.Single(SalesInvoiceAdjustmentRules.RefundLines(original, "Áo", "SKU-A", 1, 100_000, 0, 0, fallback, 0));
        Assert.Equal((-1, -100_000m, 8m, "VAT8"), (one.Quantity, one.Amount, one.VatRatePercent, one.TaxCode));
        Assert.Equal(-100_000m, one.AmountBeforeTax + one.TaxAmount);

        // Hoàn hết tiền hàng + phí ship (không gắn dòng hàng) → đảo mọi dòng
        var all = SalesInvoiceAdjustmentRules.RefundLines(original, null, null, null, 310_000, 30_000, 0, fallback, 0);
        Assert.Equal(-340_000m, all.Sum(x => x.Amount));
        Assert.Equal(3, all.Count);

        Assert.True(SalesInvoiceAdjustmentRules.GoesManual(rejected: true, 1, 6, true));
        Assert.True(SalesInvoiceAdjustmentRules.GoesManual(false, 1, 6, providerSupportsAdjustments: false));
        Assert.True(SalesInvoiceAdjustmentRules.GoesManual(false, 6, 6, true));
        Assert.False(SalesInvoiceAdjustmentRules.GoesManual(false, 2, 6, true));

        var now = DateTime.UtcNow;
        var waiting = new SalesInvoiceAdjustment { Status = SalesInvoiceAdjustmentStatus.ManualRequired, ManualRequiredAt = now.AddHours(-25) };
        Assert.True(SalesInvoiceAdjustmentRules.ReminderDue(waiting, now, 24));
        Assert.False(SalesInvoiceAdjustmentRules.ReminderDue(waiting, now, 0));
        waiting.LastRemindedAt = now.AddHours(-1);
        Assert.False(SalesInvoiceAdjustmentRules.ReminderDue(waiting, now, 24));
    }
}
