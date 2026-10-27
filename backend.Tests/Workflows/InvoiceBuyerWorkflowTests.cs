using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// P6b (user 2026-10-22): hóa đơn cho khách cá nhân hoặc công ty. Khai theo đơn > mặc định của khách > người nhận hàng;
// công ty bắt buộc tên + MST + địa chỉ; khóa khi hóa đơn đã lập; kế toán sửa người mua trước khi phát hành.
public class InvoiceBuyerWorkflowTests
{
    private static readonly Dictionary<string, string?> FakeProvider = new() { ["EInvoice:Provider"] = "Fake" };

    private static IInvoiceBuyerService Buyers(IServiceProvider sp) => sp.GetRequiredService<IInvoiceBuyerService>();
    private static ISalesInvoiceService Invoices(IServiceProvider sp) => sp.GetRequiredService<ISalesInvoiceService>();

    private static readonly InvoiceBuyerDto Company = new()
        { BuyerType = InvoiceBuyerType.Company, Name = "  Công ty TNHH Áo Đẹp ", TaxCode = "0101234567", Address = "12 Lê Lợi, Q.1, TP.HCM", Email = "ketoan@aodep.vn" };

    [Fact]
    public void Rules_validate_company_and_individual_buyers_and_pick_the_source()
    {
        var company = InvoiceBuyerRules.Normalize(Company);
        Assert.Equal(("Công ty TNHH Áo Đẹp", "0101234567"), (company.Name, company.TaxCode));
        Assert.Equal("0101234567-001", InvoiceBuyerRules.Normalize(new InvoiceBuyerDto
            { BuyerType = InvoiceBuyerType.Company, Name = "Chi nhánh", TaxCode = "0101234567-001", Address = "HN" }).TaxCode);
        Assert.Throws<BadRequestException>(() => InvoiceBuyerRules.Normalize(new InvoiceBuyerDto { BuyerType = InvoiceBuyerType.Company, TaxCode = "0101234567", Address = "x" }));     // thiếu tên
        Assert.Throws<BadRequestException>(() => InvoiceBuyerRules.Normalize(new InvoiceBuyerDto { BuyerType = InvoiceBuyerType.Company, Name = "A", Address = "x" }));                  // thiếu MST
        Assert.Throws<BadRequestException>(() => InvoiceBuyerRules.Normalize(new InvoiceBuyerDto { BuyerType = InvoiceBuyerType.Company, Name = "A", TaxCode = "12345", Address = "x" })); // MST sai
        Assert.Throws<BadRequestException>(() => InvoiceBuyerRules.Normalize(new InvoiceBuyerDto { BuyerType = InvoiceBuyerType.Company, Name = "A", TaxCode = "0101234567" }));         // thiếu địa chỉ
        Assert.Throws<BadRequestException>(() => InvoiceBuyerRules.Normalize(Company.Clone(email: "khong-hop-le")));

        // Cá nhân: mọi trường tùy chọn; MST cá nhân 10 số hoặc định danh 12 số
        Assert.Null(InvoiceBuyerRules.Normalize(new InvoiceBuyerDto { BuyerType = InvoiceBuyerType.Individual }).Name);
        Assert.Equal("079123456789", InvoiceBuyerRules.Normalize(new InvoiceBuyerDto { BuyerType = InvoiceBuyerType.Individual, TaxCode = "079 123 456 789" }).TaxCode);
        Assert.Throws<BadRequestException>(() => InvoiceBuyerRules.Normalize(new InvoiceBuyerDto { BuyerType = InvoiceBuyerType.Individual, TaxCode = "123" }));
        Assert.Throws<BadRequestException>(() => InvoiceBuyerRules.Normalize(new InvoiceBuyerDto { BuyerType = (InvoiceBuyerType)9 }));

        // Nguồn: đơn > mặc định > người nhận hàng
        var orderInfo = new OrderInvoiceInfo { BuyerType = InvoiceBuyerType.Individual, Name = "Nguyễn Văn A" };
        var profile = new CustomerInvoiceProfile { BuyerType = InvoiceBuyerType.Company, Name = "Cty B", TaxCode = "0101234567", Address = "HN" };
        Assert.Equal(new InvoiceBuyer(InvoiceBuyerType.Individual, "Nguyễn Văn A", null, "Địa chỉ giao", "a@b.vn"),
            InvoiceBuyerRules.Resolve(orderInfo, profile, "Người nhận", "a@b.vn", "Địa chỉ giao"));
        Assert.Equal(new InvoiceBuyer(InvoiceBuyerType.Company, "Cty B", "0101234567", "HN", "a@b.vn"),
            InvoiceBuyerRules.Resolve(null, profile, "Người nhận", "a@b.vn", "Địa chỉ giao"));
        Assert.Equal(new InvoiceBuyer(InvoiceBuyerType.Individual, "Người nhận", null, "Địa chỉ giao", "a@b.vn"),
            InvoiceBuyerRules.Resolve(null, null, "Người nhận", "a@b.vn", "Địa chỉ giao"));
    }

    [Fact]
    public async Task Company_buyer_declared_on_the_order_is_printed_on_the_invoice_and_locked_afterwards()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync(FakeProvider);
        await using var _ = app;
        int customerId;
        await using (var db = app.CreateDbContext())
            customerId = (await db.Set<es.Order>().Where(x => x.Id == orderId).Select(x => x.UserID).SingleAsync())!.Value;

        // Khách khai sau khi đặt (trước khi hóa đơn được lập); đơn người khác 404
        app.ActAs(customerId, "Customer");
        Assert.Null(await app.RunAsync(sp => Buyers(sp).GetForMyOrderAsync(orderId)));
        var saved = await app.RunAsync(sp => Buyers(sp).SetForMyOrderAsync(orderId, Company));
        Assert.Equal(InvoiceBuyerType.Company, saved.BuyerType);
        Assert.Equal("0101234567", (await app.RunAsync(sp => Buyers(sp).GetForMyOrderAsync(orderId)))!.TaxCode);
        app.ActAs(customerId + 100, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Buyers(sp).SetForMyOrderAsync(orderId, Company)));

        // Hóa đơn lập + phát hành với người mua là công ty
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        await app.RunAsync(sp => Invoices(sp).ProcessDueAsync());
        await using (var db = app.CreateDbContext())
        {
            var invoice = await db.Set<SalesInvoice>().SingleAsync(x => x.OrderId == orderId);
            Assert.Equal((SalesInvoiceStatus.Issued, InvoiceBuyerType.Company, "Công ty TNHH Áo Đẹp", "0101234567", "ketoan@aodep.vn"),
                (invoice.Status, invoice.BuyerType, invoice.BuyerName, invoice.BuyerTaxCode, invoice.BuyerEmail));
        }

        // Đã lập hóa đơn → khách không đổi được nữa; khách thấy người mua trên hóa đơn
        app.ActAs(customerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Buyers(sp).SetForMyOrderAsync(orderId,
            new InvoiceBuyerDto { BuyerType = InvoiceBuyerType.Individual })));
        var mine = await app.RunAsync(sp => Invoices(sp).GetForMyOrderAsync(orderId));
        Assert.Equal((InvoiceBuyerType.Company, "0101234567"), (mine.BuyerType, mine.BuyerTaxCode));
    }

    [Fact]
    public async Task Saved_profile_is_used_when_the_order_has_none_and_the_accountant_can_fix_the_buyer_before_issue()
    {
        var config = new Dictionary<string, string?>(FakeProvider);
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync(config);
        await using var _ = app;
        int customerId;
        await using (var db = app.CreateDbContext())
        {
            customerId = (await db.Set<es.Order>().Where(x => x.Id == orderId).Select(x => x.UserID).SingleAsync())!.Value;
            // Sự kiện "đã giao" chưa dispatch → hóa đơn chưa lập, khách còn kịp lưu thông tin mặc định
            Assert.False(await db.Set<SalesInvoice>().AnyAsync());
        }

        app.ActAs(customerId, "Customer");
        Assert.Null(await app.RunAsync(sp => Buyers(sp).GetMyProfileAsync()));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Buyers(sp).SetMyProfileAsync(new InvoiceBuyerDto { BuyerType = InvoiceBuyerType.Company, Name = "X" })));
        await app.RunAsync(sp => Buyers(sp).SetMyProfileAsync(Company.Clone(taxCode: "0309999999")));
        Assert.Equal("0309999999", (await app.RunAsync(sp => Buyers(sp).GetMyProfileAsync()))!.TaxCode);

        // Nhà cung cấp từ chối MST → kế toán sửa người mua → phát hành lại
        var fake = app.RunAsync(sp => Task.FromResult(sp.GetRequiredService<FakeEInvoiceProvider>())).Result;
        fake.RejectNext = true;
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        await app.RunAsync(sp => Invoices(sp).ProcessDueAsync());
        SalesInvoice rejected;
        await using (var db = app.CreateDbContext())
            rejected = await db.Set<SalesInvoice>().SingleAsync(x => x.OrderId == orderId);
        Assert.Equal(("0309999999", InvoiceBuyerType.Company), (rejected.BuyerTaxCode, rejected.BuyerType));
        Assert.NotNull(rejected.ReviewRequiredAt);

        app.ActAs(1, "Admin");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Invoices(sp).UpdateBuyerAsync(rejected.Id, new InvoiceBuyerDto { BuyerType = InvoiceBuyerType.Company, Name = "A" })));
        var fixedBuyer = await app.RunAsync(sp => Invoices(sp).UpdateBuyerAsync(rejected.Id, Company));
        Assert.Equal("0101234567", fixedBuyer.BuyerTaxCode);
        var issued = await app.RunAsync(sp => Invoices(sp).RetryAsync(rejected.Id));
        Assert.Equal(SalesInvoiceStatus.Issued, issued.Status);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Invoices(sp).UpdateBuyerAsync(rejected.Id, Company)));   // đã phát hành

        // Khách xóa mặc định
        app.ActAs(customerId, "Customer");
        await app.RunAsync(sp => Buyers(sp).DeleteMyProfileAsync());
        Assert.Null(await app.RunAsync(sp => Buyers(sp).GetMyProfileAsync()));
    }
}

internal static class InvoiceBuyerDtoTestExtensions
{
    public static InvoiceBuyerDto Clone(this InvoiceBuyerDto x, string? email = null, string? taxCode = null) => new()
        { BuyerType = x.BuyerType, Name = x.Name, TaxCode = taxCode ?? x.TaxCode, Address = x.Address, Email = email ?? x.Email };
}
