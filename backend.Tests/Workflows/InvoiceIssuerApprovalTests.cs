using backend.Tests.Infrastructure;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static backend.Tests.Workflows.InvoiceIssuerWorkflowTests;

namespace backend.Tests.Workflows;

// E6 (design/einvoice.md §8 + §8.1): hồ sơ hóa đơn phải được kiểm chứng — kiểm tự động ký hiệu / mẫu số, kế toán (khác người khai) duyệt khi có
// thông báo chấp nhận của cơ quan thuế, khóa sau duyệt (sửa = bản đề xuất), nhà cung cấp thật không phát hành khi còn lỗi, cảnh báo ngưỡng 1 tỷ.
public class InvoiceIssuerApprovalTests
{
    private const int AdminId = 1;
    private static readonly DateTime Now = new(2026, 10, 29, 0, 0, 0, DateTimeKind.Utc);

    private static IInvoiceIssuerProfileService Profiles(IServiceProvider sp) => sp.GetRequiredService<IInvoiceIssuerProfileService>();

    [Theory]
    [InlineData("1", "C26TAA", InvoiceKind.Standard, TaxMethod.Deduction, 0)]
    [InlineData("1", "1C26TAA", InvoiceKind.Standard, TaxMethod.Deduction, 0)]
    [InlineData("1", "C26MAA", InvoiceKind.CashRegister, TaxMethod.Deduction, 0)]
    [InlineData("2", "C26TAA", InvoiceKind.Standard, TaxMethod.Deduction, 1)]      // khấu trừ phải mẫu số 1
    [InlineData("1", "C26TAA", InvoiceKind.CashRegister, TaxMethod.Deduction, 1)]  // máy tính tiền cần loại M
    [InlineData("1", "C26MAA", InvoiceKind.Standard, TaxMethod.Deduction, 1)]      // M chỉ cho máy tính tiền
    [InlineData("1", "K26MAA", InvoiceKind.CashRegister, TaxMethod.Deduction, 1)]  // máy tính tiền là hóa đơn có mã
    [InlineData("1", "C25TAA", InvoiceKind.Standard, TaxMethod.Deduction, 1)]      // ký hiệu năm cũ
    [InlineData("1", "2C26TAA", InvoiceKind.Standard, TaxMethod.Deduction, 1)]     // số đầu ≠ mẫu số
    [InlineData("1", "C26XAA", InvoiceKind.Standard, TaxMethod.Deduction, 1)]      // sai định dạng
    [InlineData("2", "C26TAA", InvoiceKind.Standard, TaxMethod.Direct, 0)]
    public void Series_and_template_are_checked_against_the_declared_regime(string template, string series, InvoiceKind kind, TaxMethod method, int problems) =>
        Assert.Equal(problems, InvoiceSeriesRules.Problems(template, series, kind, method, "0101234567", LegalEntityType.Enterprise, false, Now).Count);

    [Fact]
    public async Task Only_an_accountant_other_than_the_declarer_approves_with_the_tax_notice_and_changes_wait_as_revisions()
    {
        await using var app = new AppHarness();
        app.ActAs(AdminId, "Admin");
        var bad = Shop();
        bad.Series = "C25TAA";
        var shop = await app.RunAsync(sp => Profiles(sp).UpsertAsync(null, bad));
        Assert.Contains(shop.Problems, x => x.Contains("năm"));
        var accountant = await AccountantAsync(app);

        // Admin (người khai) không duyệt được; kế toán: còn lỗi → 400; chưa có thông báo chấp nhận → 400
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Profiles(sp).ApproveAsync(shop.ProfileId, new InvoiceIssuerDecisionDto())));
        app.ActAs(accountant, "Customer", "Accountant");
        Assert.Contains("còn lỗi", (await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Profiles(sp).ApproveAsync(shop.ProfileId, new InvoiceIssuerDecisionDto())))).Message);
        app.ActAs(AdminId, "Admin");
        shop = await app.RunAsync(sp => Profiles(sp).UpsertAsync(null, Shop()));
        Assert.Empty(shop.Problems);
        app.ActAs(accountant, "Customer", "Accountant");
        Assert.Contains("01/TB-ĐKĐT", (await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Profiles(sp).ApproveAsync(shop.ProfileId, new InvoiceIssuerDecisionDto())))).Message);
        await AddAcceptanceAsync(app, shop.ProfileId);

        // Kế toán cũng là người khai → 403
        await using (var db = app.CreateDbContext())
            await db.Set<InvoiceIssuerProfile>().Where(x => x.Id == shop.ProfileId).ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedByUserId, accountant));
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Profiles(sp).ApproveAsync(shop.ProfileId, new InvoiceIssuerDecisionDto())));
        await using (var db = app.CreateDbContext())
            await db.Set<InvoiceIssuerProfile>().Where(x => x.Id == shop.ProfileId).ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedByUserId, AdminId));
        var approved = await app.RunAsync(sp => Profiles(sp).ApproveAsync(shop.ProfileId, new InvoiceIssuerDecisionDto { Note = "Đã đối chiếu 01/TB-ĐKĐT" }));
        Assert.Equal(accountant, approved.RegimeConfirmedByUserId);
        // Màn hình hiện tên người duyệt / người khai thay vì #id
        var (adminName, accountantName) = (await TestFixtures.UserNameAsync(app, AdminId), await TestFixtures.UserNameAsync(app, accountant));
        Assert.Equal((accountantName, adminName), (approved.RegimeConfirmedByUserName, approved.UpdatedByUserName));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Profiles(sp).ApproveAsync(shop.ProfileId, new InvoiceIssuerDecisionDto())));

        // Đã duyệt: Admin sửa → bản đề xuất, bản đang dùng giữ nguyên; kế toán từ chối cần lý do; đề xuất lại rồi duyệt → áp dụng
        app.ActAs(AdminId, "Admin");
        var changed = Shop();
        changed.SellerAddress = "Hồ Chí Minh";
        var proposed = await app.RunAsync(sp => Profiles(sp).UpsertAsync(null, changed));
        Assert.Equal(("Hà Nội", adminName), (proposed.SellerAddress, proposed.PendingRevision!.ProposedByUserName));
        app.ActAs(accountant, "Customer", "Accountant");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Profiles(sp).RejectRevisionAsync(shop.ProfileId, new InvoiceIssuerDecisionDto())));
        var rejected = await app.RunAsync(sp => Profiles(sp).RejectRevisionAsync(shop.ProfileId, new InvoiceIssuerDecisionDto { Note = "Sai địa chỉ ĐKKD" }));
        Assert.Null(rejected.PendingRevision);
        app.ActAs(AdminId, "Admin");
        changed.SellerAddress = "Hà Nội, Việt Nam";
        await app.RunAsync(sp => Profiles(sp).UpsertAsync(null, changed));
        app.ActAs(accountant, "Customer", "Accountant");
        var applied = await app.RunAsync(sp => Profiles(sp).ApproveAsync(shop.ProfileId, new InvoiceIssuerDecisionDto()));
        Assert.Equal(("Hà Nội, Việt Nam", (InvoiceIssuerRevisionDto?)null), (applied.SellerAddress, applied.PendingRevision));
        var history = await app.RunAsync(sp => Profiles(sp).GetRevisionsAsync(shop.ProfileId));
        Assert.Equal([InvoiceIssuerRevisionStatus.Approved, InvoiceIssuerRevisionStatus.Rejected], history.Select(x => x.Status));
        Assert.All(history, x => Assert.Equal((adminName, accountantName), (x.ProposedByUserName, x.DecidedByUserName)));
        // Chứng từ của hồ sơ đã duyệt không gỡ được
        int documentId;
        await using (var db = app.CreateDbContext())
            documentId = (await db.Set<InvoiceIssuerDocument>().SingleAsync()).Id;
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => sp.GetRequiredService<IInvoiceIssuerDocumentService>().RemoveAsync(documentId)));
    }

    [Fact]
    public async Task Real_provider_does_not_issue_while_the_profile_still_has_problems()
    {
        var real = new NamedProvider("MISA");
        await using var app = AppHarness.WithServices(FakeProvider, services => services.AddSingleton<IEInvoiceProvider>(real));
        var (shiftId, storeId, cashier) = await CounterAsync(app);
        app.ActAs(AdminId, "Admin");
        var dto = Shop();
        dto.ProviderCode = "MISA";
        var profile = await app.RunAsync(sp => Profiles(sp).UpsertAsync(null, dto));
        await AddAcceptanceAsync(app, profile.ProfileId);
        await ApproveAsync(app, profile.ProfileId);
        // Sang năm mới (giả lập): ký hiệu hồ sơ là năm cũ → còn lỗi → không phát hành, cần kế toán xem
        await using (var db = app.CreateDbContext())
            await db.Set<InvoiceIssuerProfile>().Where(x => x.Id == profile.ProfileId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Series, "C20TAA"));

        app.ActAs(cashier, "Customer", "Cashier");
        var receipt = await app.RunAsync(sp => sp.GetRequiredService<IPosSaleService>().SellAsync(shiftId, new PosSaleRequestDto
        {
            IdempotencyKey = "e6-1", PaymentMethod = PaymentMethodType.Cash, Lines = [new PosSaleLineDto { ProductVariantId = 5, Quantity = 1 }]
        }));
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        app.ActAs(AdminId, "Admin");
        Assert.Equal(0, await app.RunAsync(sp => sp.GetRequiredService<ISalesInvoiceService>().ProcessDueAsync()));
        await using (var db = app.CreateDbContext())
        {
            var invoice = await db.Set<SalesInvoice>().AsNoTracking().SingleAsync(x => x.OrderId == receipt.OrderId);
            Assert.NotNull(invoice.ReviewRequiredAt);
            Assert.Contains("còn lỗi", invoice.LastError);
        }
        Assert.Equal(0, real.Calls);
    }

    [Fact]
    public async Task Small_household_is_warned_once_per_level_when_yearly_revenue_nears_and_passes_one_billion()
    {
        await using var app = new AppHarness();
        app.ActAs(AdminId, "Admin");
        var household = new InvoiceIssuerProfileUpsertDto
        {
            SellerName = "Hộ kinh doanh A", SellerTaxCode = "0101234567", EntityType = LegalEntityType.HouseholdBusiness, TaxMethod = TaxMethod.Direct,
            TemplateCode = "2", Series = $"C{DateTime.UtcNow.Year % 100:D2}TAA", Kind = InvoiceKind.Standard, Timing = IssueTiming.OnDelivery
        };
        var profile = await app.RunAsync(sp => Profiles(sp).UpsertAsync(null, household));
        var accountant = await AccountantAsync(app);
        var check = (IServiceProvider sp) => sp.GetRequiredService<IInvoiceRevenueThresholdService>().CheckAsync();
        await using (var db = app.CreateDbContext())
            await db.Set<Order>().Where(x => x.Id == 1).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.OrderFulfillmentStatus, OrderFulfillmentStatus.Delivered).SetProperty(x => x.DeliveredAt, DateTime.UtcNow)
                .SetProperty(x => x.TotalAmount, 500_000_000m));
        Assert.Equal(0, await app.RunAsync(check));   // 50 % < 90 %

        await using (var db = app.CreateDbContext())
            await db.Set<Order>().Where(x => x.Id == 1).ExecuteUpdateAsync(s => s.SetProperty(x => x.TotalAmount, 950_000_000m));
        Assert.Equal(1, await app.RunAsync(check));
        Assert.Equal(0, await app.RunAsync(check));   // cùng mức → không báo lại
        await using (var db = app.CreateDbContext())
            await db.Set<Order>().Where(x => x.Id == 1).ExecuteUpdateAsync(s => s.SetProperty(x => x.TotalAmount, 1_000_000_000m));
        Assert.Equal(1, await app.RunAsync(check));

        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        await using (var db = app.CreateDbContext())
        {
            Assert.Equal(2, await db.UserNotifications.CountAsync(x => x.UserId == accountant && x.Notification.NotificationType == NotificationTypes.InvoiceRevenueThreshold));
            Assert.Equal(2, await db.UserNotifications.CountAsync(x => x.UserId == AdminId && x.Notification.NotificationType == NotificationTypes.InvoiceRevenueThreshold));
            Assert.Equal((DateTime.UtcNow.Year, 2), await db.Set<InvoiceIssuerProfile>().Where(x => x.Id == profile.ProfileId).Select(x => new ValueTuple<int, int>(x.RevenueAlertYear!.Value, x.RevenueAlertLevel)).SingleAsync());
        }
    }

    [Fact]
    public void Revenue_levels_and_alert_rule()
    {
        Assert.Equal(0, InvoiceRevenueThresholdRules.Level(899_999_999m, 90));
        Assert.Equal(1, InvoiceRevenueThresholdRules.Level(900_000_000m, 90));
        Assert.Equal(2, InvoiceRevenueThresholdRules.Level(1_000_000_000m, 90));
        Assert.True(InvoiceRevenueThresholdRules.ShouldAlert(null, 0, 2026, 1));
        Assert.False(InvoiceRevenueThresholdRules.ShouldAlert(2026, 1, 2026, 1));
        Assert.True(InvoiceRevenueThresholdRules.ShouldAlert(2025, 2, 2026, 1));   // năm mới đếm lại
    }
}
