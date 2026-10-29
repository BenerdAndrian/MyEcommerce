using backend.Tests.Infrastructure;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// I2 (design/einvoice.md, user duyệt 2026-10-27): hồ sơ phát hành theo shop / cửa hàng + diện pháp lý kiểm bằng bảng luật,
// đơn tại quầy có hóa đơn (sự kiện CounterSaleCompleted), thuế suất theo nhóm hàng trên từng dòng, nhà cung cấp thật chỉ
// phát hành khi kế toán đã xác nhận diện pháp lý.
public class InvoiceIssuerWorkflowTests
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

    [Fact]
    public async Task Profiles_validate_seller_and_regime_and_a_regime_change_needs_a_new_confirmation()
    {
        await using var app = new AppHarness();
        app.ActAs(AdminId, "Admin");

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Profiles(sp).UpsertAsync(null, Shop(taxCode: "12"))));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Profiles(sp).UpsertAsync(null, new InvoiceIssuerProfileUpsertDto())));
        var shop = await app.RunAsync(sp => Profiles(sp).UpsertAsync(null, Shop()));
        Assert.Null(shop.RegimeConfirmedAt);
        Assert.Equal("2025-06-01", shop.RegimeRuleVersion);
        await AddAcceptanceAsync(app, shop.ProfileId);
        var confirmed = await ApproveAsync(app, shop.ProfileId);
        Assert.NotNull(confirmed.RegimeConfirmedAt);

        // E6d: đã duyệt → sửa (ký hiệu hay diện) thành bản đề xuất chờ kế toán, hồ sơ đang dùng giữ nguyên + vẫn đã duyệt
        var renamed = Shop();
        renamed.Series = $"1C{DateTime.UtcNow.Year % 100:D2}TBB";
        var proposed = await app.RunAsync(sp => Profiles(sp).UpsertAsync(null, renamed));
        Assert.NotNull(proposed.RegimeConfirmedAt);
        Assert.Equal(Shop().Series, proposed.Series);
        Assert.Equal(renamed.Series, proposed.PendingRevision!.Proposed.Series);
        renamed.SellsDirectlyToConsumers = false;
        var regimeChange = await app.RunAsync(sp => Profiles(sp).UpsertAsync(null, renamed));
        Assert.True(regimeChange.SellsDirectlyToConsumers);   // bản đang dùng không đổi
        Assert.False(regimeChange.PendingRevision!.Proposed.SellsDirectlyToConsumers);   // bản đề xuất mới thay bản cũ

        // Hồ sơ cửa hàng: bán lẻ trực tiếp → bắt buộc hóa đơn máy tính tiền
        var store = await app.RunAsync(sp => sp.GetRequiredService<IStoreService>().CreateAsync(new StoreUpsertDto { Code = "HN", Name = "HN", WarehouseId = 1 }));
        var counter = new InvoiceIssuerProfileUpsertDto
        {
            EntityType = LegalEntityType.Enterprise, SellsDirectlyToConsumers = true, Kind = InvoiceKind.Standard, Timing = IssueTiming.AtSale
        };
        var error = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Profiles(sp).UpsertAsync(store.StoreId, counter)));
        Assert.Contains("máy tính tiền", error.Message);
        counter.Kind = InvoiceKind.CashRegister;
        var storeProfile = await app.RunAsync(sp => Profiles(sp).UpsertAsync(store.StoreId, counter));
        Assert.Equal((InvoiceKind?)InvoiceKind.CashRegister, storeProfile.RequiredKind);
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Profiles(sp).UpsertAsync(999, counter)));

        // Cửa hàng không ghi người bán → lấy của hồ sơ mặc định
        var resolved = await app.RunAsync(sp => Profiles(sp).ResolveAsync(store.StoreId));
        Assert.Equal(("Công ty Demo", "0101234567", InvoiceKind.CashRegister, IssueTiming.AtSale), (resolved.SellerName, resolved.SellerTaxCode, resolved.Kind, resolved.Timing));
    }

    [Fact]
    public async Task Counter_sale_gets_an_invoice_with_tax_per_product_group()
    {
        await using var app = new AppHarness(FakeProvider);
        var (shiftId, storeId, cashier) = await CounterAsync(app);

        // Nhóm thuế 8 % gán cho sản phẩm của variant 5; còn lại theo mặc định 10 %
        app.ActAs(AdminId, "Admin");
        var vat8 = await app.RunAsync(sp => sp.GetRequiredService<ITaxCategoryService>().CreateAsync(new TaxCategoryUpsertDto { Code = "vat8", Name = "Giảm thuế 8%", RatePercent = 8 }));
        int productOf5;
        await using (var db = app.CreateDbContext())
            productOf5 = (await db.Set<ProductVariants>().SingleAsync(x => x.Id == 5)).ProductID;
        await app.RunAsync(sp => sp.GetRequiredService<ITaxCategoryService>().AssignToProductAsync(productOf5, vat8.TaxCategoryId));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => sp.GetRequiredService<ITaxCategoryService>()
            .CreateAsync(new TaxCategoryUpsertDto { Code = "KCT", Name = "Không chịu thuế", RatePercent = 5, NotSubjectToVat = true })));

        // Hồ sơ cửa hàng: hóa đơn máy tính tiền, lập ngay khi bán
        await app.RunAsync(sp => Profiles(sp).UpsertAsync(null, Shop()));
        await app.RunAsync(sp => Profiles(sp).UpsertAsync(storeId, new InvoiceIssuerProfileUpsertDto
        {
            EntityType = LegalEntityType.Enterprise, SellsDirectlyToConsumers = true, Kind = InvoiceKind.CashRegister, Timing = IssueTiming.AtSale, Series = "1K26MTT"
        }));

        app.ActAs(cashier, "Customer", "Cashier");
        var receipt = await app.RunAsync(sp => sp.GetRequiredService<IPosSaleService>().SellAsync(shiftId, new PosSaleRequestDto
        {
            IdempotencyKey = "inv-1", PaymentMethod = PaymentMethodType.Cash,
            Lines = [new PosSaleLineDto { ProductVariantId = 1, Quantity = 1 }, new PosSaleLineDto { ProductVariantId = 5, Quantity = 1 }]
        }));
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());

        await using (var db = app.CreateDbContext())
        {
            var invoice = await db.Set<SalesInvoice>().AsNoTracking().SingleAsync(x => x.OrderId == receipt.OrderId);
            Assert.Equal((InvoiceKind.CashRegister, (decimal?)null, receipt.TotalAmount), (invoice.Kind, invoice.VatRatePercent, invoice.TotalAmount));
            var lines = System.Text.Json.JsonSerializer.Deserialize<List<SalesInvoiceLine>>(invoice.LinesJson)!;
            Assert.Equal([10m, 8m], lines.Select(x => x.VatRatePercent));
            Assert.Equal("VAT8", lines[1].TaxCode);
            Assert.Equal(invoice.TaxAmount, lines.Sum(x => x.TaxAmount));
            Assert.Equal(invoice.TotalAmount, invoice.AmountBeforeTax + invoice.TaxAmount);
        }

        // Nhà cung cấp giả phát hành (môi trường dev, không cần xác nhận diện)
        app.ActAs(AdminId, "Admin");
        Assert.Equal(1, await app.RunAsync(sp => sp.GetRequiredService<ISalesInvoiceService>().ProcessDueAsync()));
    }

    [Fact]
    public async Task Counter_sale_without_any_profile_still_gets_an_invoice()
    {
        await using var app = new AppHarness(FakeProvider);
        var (shiftId, _, cashier) = await CounterAsync(app);
        app.ActAs(cashier, "Customer", "Cashier");
        var receipt = await app.RunAsync(sp => sp.GetRequiredService<IPosSaleService>().SellAsync(shiftId, new PosSaleRequestDto
        {
            IdempotencyKey = "inv-2", PaymentMethod = PaymentMethodType.Cash, Lines = [new PosSaleLineDto { ProductVariantId = 5, Quantity = 1 }]
        }));
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        await using var db = app.CreateDbContext();
        var invoice = await db.Set<SalesInvoice>().AsNoTracking().SingleAsync(x => x.OrderId == receipt.OrderId);
        Assert.Equal((InvoiceKind.Standard, (int?)null, 10m), (invoice.Kind, invoice.IssuerProfileId, invoice.VatRatePercent!.Value));
    }

    [Fact]
    public async Task Real_provider_issues_only_after_the_regime_is_confirmed()
    {
        var real = new NamedProvider("MISA");
        await using var app = AppHarness.WithServices(FakeProvider, services => services.AddSingleton<IEInvoiceProvider>(real));
        var (shiftId, storeId, cashier) = await CounterAsync(app);
        app.ActAs(AdminId, "Admin");
        var shopDto = Shop();
        shopDto.ProviderCode = "MISA";
        var profile = await app.RunAsync(sp => Profiles(sp).UpsertAsync(null, shopDto));

        app.ActAs(cashier, "Customer", "Cashier");
        var receipt = await app.RunAsync(sp => sp.GetRequiredService<IPosSaleService>().SellAsync(shiftId, new PosSaleRequestDto
        {
            IdempotencyKey = "inv-3", PaymentMethod = PaymentMethodType.Cash, Lines = [new PosSaleLineDto { ProductVariantId = 5, Quantity = 1 }]
        }));
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());

        app.ActAs(AdminId, "Admin");
        var invoices = (IServiceProvider sp) => sp.GetRequiredService<ISalesInvoiceService>();
        Assert.Equal(0, await app.RunAsync(sp => invoices(sp).ProcessDueAsync()));
        int invoiceId;
        await using (var db = app.CreateDbContext())
        {
            var invoice = await db.Set<SalesInvoice>().AsNoTracking().SingleAsync(x => x.OrderId == receipt.OrderId);
            Assert.NotNull(invoice.ReviewRequiredAt);
            Assert.Contains("chưa được kế toán xác nhận", invoice.LastError);
            invoiceId = invoice.Id;
        }
        Assert.Equal(0, real.Calls);

        // Kế toán xác nhận diện → phát hành lại qua đúng nhà cung cấp của hồ sơ, kèm người bán
        await AddAcceptanceAsync(app, profile.ProfileId);
        await ApproveAsync(app, profile.ProfileId);
        var issued = await app.RunAsync(sp => invoices(sp).RetryAsync(invoiceId));
        Assert.Equal((SalesInvoiceStatus.Issued, "MISA"), (issued.Status, issued.ProviderCode));
        Assert.Equal("0101234567", real.LastRequest!.SellerTaxCode);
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

    internal static async Task<(int ShiftId, int StoreId, int Cashier)> CounterAsync(AppHarness app)
    {
        app.ActAs(AdminId, "Admin");
        var store = await app.RunAsync(sp => sp.GetRequiredService<IStoreService>().CreateAsync(new StoreUpsertDto { Code = "HN", Name = "HN", WarehouseId = 1 }));
        int cashier;
        await using (var db = app.CreateDbContext())
        {
            var customerRole = await db.Set<Role>().SingleAsync(x => x.RoleName == "Customer");
            var user = new User
            {
                UserName = "inv_cashier", Email = "inv_cashier@example.com", HashedPassword = "!", RoleID = customerRole.Id,
                EmailConfirmedAt = DateTime.UtcNow, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
            };
            db.Add(user);
            await db.SaveChangesAsync();
            db.Add(new UserRole { UserId = user.Id, RoleId = (await db.Set<Role>().SingleAsync(x => x.RoleName == "Cashier")).Id, CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
            cashier = user.Id;
        }
        await app.RunAsync(sp => sp.GetRequiredService<IStoreService>().AssignAsync(cashier, store.StoreId));
        var register = await app.RunAsync(sp => sp.GetRequiredService<IPosRegisterService>().CreateAsync(store.StoreId, new PosRegisterUpsertDto { Code = "Q1", Name = "Q1" }));
        app.ActAs(cashier, "Customer", "Cashier");
        var shift = await app.RunAsync(sp => sp.GetRequiredService<IPosShiftService>().OpenAsync(register.RegisterId, new OpenShiftDto { OpeningCash = 0 }));
        return (shift.ShiftId, store.StoreId, cashier);
    }
}
