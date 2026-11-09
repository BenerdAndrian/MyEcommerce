using backend.Tests.Infrastructure;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// I2 (design/einvoice.md, user duyệt 2026-10-27): hồ sơ phát hành theo shop / cửa hàng + diện pháp lý kiểm bằng bảng luật,
// đơn tại quầy có hóa đơn (sự kiện CounterSaleCompleted), thuế suất theo nhóm hàng trên từng dòng, nhà cung cấp thật chỉ
// phát hành khi kế toán đã xác nhận diện pháp lý.
public partial class InvoiceIssuerWorkflowTests
{
    private const int AdminId = 1;
    internal static readonly Dictionary<string, string?> FakeProvider = new() { ["EInvoice:Provider"] = "Fake" };
    private static readonly DateTime Now2026 = new(2026, 10, 27, 0, 0, 0, DateTimeKind.Utc);

    private static IInvoiceIssuerProfileService Profiles(IServiceProvider sp) => sp.GetRequiredService<IInvoiceIssuerProfileService>();

    internal static InvoiceIssuerProfileUpsertDto Shop(string taxCode = "0101234567") => new()
    {
        SellerName = "Công ty Demo", SellerTaxCode = taxCode, SellerAddress = "Hà Nội", TemplateCode = "1", Series = $"C{DateTime.UtcNow.Year % 100:D2}TAA",
        EntityType = LegalEntityType.Enterprise, SellsDirectlyToConsumers = true, Kind = InvoiceKind.Standard, Timing = IssueTiming.OnDelivery
    };

    // E6: kế toán (khác người khai) duyệt, có thông báo chấp nhận của cơ quan thuế
    internal static async Task<int> AccountantAsync(AppHarness app, string userName = "ketoan")
    {
        await using var db = app.CreateDbContext();
        var customer = await db.Set<Role>().SingleAsync(x => x.RoleName == "Customer");
        var user = new User
        {
            UserName = userName, Email = $"{userName}@example.com", HashedPassword = "!", RoleID = customer.Id,
            EmailConfirmedAt = DateTime.UtcNow, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
        };
        db.Add(user);
        await db.SaveChangesAsync();
        db.Add(new UserRole { UserId = user.Id, RoleId = (await db.Set<Role>().SingleAsync(x => x.RoleName == "Accountant")).Id, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        return user.Id;
    }

    internal static async Task AddAcceptanceAsync(AppHarness app, int profileId)
    {
        await using var db = app.CreateDbContext();
        db.Add(new InvoiceIssuerDocument
        {
            ProfileId = profileId, Kind = InvoiceIssuerDocumentKind.TaxAuthorityAcceptance, FileName = "01-TB-DKDT.pdf", ContentType = "application/pdf",
            SizeBytes = 1, StoragePublicId = "test/01", StorageResourceType = "raw", StorageDeliveryType = "authenticated", UploadedByUserId = AdminId,
            UploadedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }

    internal static async Task<InvoiceIssuerProfileDto> ApproveAsync(AppHarness app, int profileId, int? accountant = null)
    {
        var id = accountant ?? await AccountantAsync(app, $"kt{Guid.NewGuid():N}"[..12]);
        app.ActAs(id, "Customer", "Accountant");
        try
        {
            return await app.RunAsync(sp => sp.GetRequiredService<IInvoiceIssuerProfileService>().ApproveAsync(profileId, new InvoiceIssuerDecisionDto()));
        }
        finally
        {
            app.ActAs(AdminId, "Admin");
        }
    }

    [Fact]
    public void Regime_rules_decide_the_required_kind_and_allowed_timings()
    {
        var household = new InvoiceRegime(LegalEntityType.HouseholdBusiness, true, true, TaxMethod.Direct);
        var smallHousehold = household with { AnnualRevenueAtLeastOneBillion = false };
        var wholesaler = new InvoiceRegime(LegalEntityType.Enterprise, false, false, TaxMethod.Deduction);
        var retailer = wholesaler with { SellsDirectlyToConsumers = true };

        Assert.Equal(InvoiceKind.CashRegister, InvoiceRegimeRules.Evaluate(household, forStore: true, Now2026).RequiredKind);
        Assert.Equal(InvoiceKind.CashRegister, InvoiceRegimeRules.Evaluate(retailer, forStore: true, Now2026).RequiredKind);
        Assert.Null(InvoiceRegimeRules.Evaluate(smallHousehold, forStore: true, Now2026).RequiredKind);
        Assert.Null(InvoiceRegimeRules.Evaluate(wholesaler, forStore: true, Now2026).RequiredKind);
        Assert.Null(InvoiceRegimeRules.Evaluate(retailer, forStore: false, Now2026).RequiredKind);   // đơn online giao hàng
        Assert.Equal("2025-06-01", InvoiceRegimeRules.Evaluate(retailer, true, Now2026).RuleVersion);

        // Online chỉ lập khi giao; tại quầy lập ngay khi bán hoặc khi giao (cùng lúc); khi khách yêu cầu / gộp cuối ngày chưa mở
        Assert.Equal([IssueTiming.OnDelivery], InvoiceRegimeRules.Evaluate(wholesaler, false, Now2026).AllowedTimings);
        Assert.Throws<BadRequestException>(() => InvoiceRegimeRules.EnsureAllowed(retailer, true, InvoiceKind.Standard, IssueTiming.AtSale, Now2026));
        Assert.Throws<BadRequestException>(() => InvoiceRegimeRules.EnsureAllowed(wholesaler, true, InvoiceKind.Standard, IssueTiming.EndOfDayBatch, Now2026));
        Assert.Throws<BadRequestException>(() => InvoiceRegimeRules.EnsureAllowed(wholesaler, false, InvoiceKind.Standard, IssueTiming.AtSale, Now2026));
        InvoiceRegimeRules.EnsureAllowed(retailer, true, InvoiceKind.CashRegister, IssueTiming.AtSale, Now2026);

        Assert.True(InvoiceIssuePolicy.CreatesOn(InvoiceTrigger.CounterSaleCompleted, IssueTiming.OnDelivery));
        Assert.True(InvoiceIssuePolicy.CreatesOn(InvoiceTrigger.CounterSaleCompleted, IssueTiming.AtSale));
        // s15v O3-1: hồ sơ cửa hàng "ngay khi bán" + đơn chờ khách nhận sau → lập lúc khách nhận (Delivered)
        Assert.True(InvoiceIssuePolicy.CreatesOn(InvoiceTrigger.OrderDelivered, IssueTiming.AtSale));
        Assert.False(InvoiceIssuePolicy.CreatesOn(InvoiceTrigger.OrderDelivered, IssueTiming.OnCustomerRequest));
    }

    internal sealed class NamedProvider(string code) : IEInvoiceProvider
    {
        public string Code => code;
        public int Calls { get; private set; }
        public EInvoiceIssueRequest? LastRequest { get; private set; }

        public Task<EInvoiceIssueResult> IssueAsync(EInvoiceIssueRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            LastRequest = request;
            return Task.FromResult(new EInvoiceIssueResult("0000001", "1C26TAA", "LOOKUP", DateTime.UtcNow));
        }

        public Task<EInvoiceIssueResult?> FindByReferenceAsync(string reference, CancellationToken cancellationToken) => Task.FromResult<EInvoiceIssueResult?>(null);
        public Task CancelAsync(string invoiceNo, string reason, CancellationToken cancellationToken) => Task.CompletedTask;
    }

}
