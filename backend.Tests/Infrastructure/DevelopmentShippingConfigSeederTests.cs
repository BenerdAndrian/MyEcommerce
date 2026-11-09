using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Infrastructure;

// Giá trị cấu hình ở đây là giá trị test (như TestFixtures), không phải giới hạn/tỷ giá thật.
public class DevelopmentShippingConfigSeederTests
{
    private static readonly Dictionary<string, string?> TestSeedConfig = new()
    {
        ["DevSeed:Shipping:ParcelLimits:MaxParcelWeight"] = "30000",
        ["DevSeed:Shipping:ParcelLimits:MaxParcelLength"] = "150",
        ["DevSeed:Shipping:ParcelLimits:MaxParcelWidth"] = "150",
        ["DevSeed:Shipping:ParcelLimits:MaxParcelHeight"] = "150",
        ["DevSeed:Shipping:ParcelLimits:MaxParcelDimensionSum"] = "300",
        ["DevSeed:Shipping:OversizedLimits:OversizedMaxWeight"] = "1000000",
        ["DevSeed:Shipping:OversizedLimits:OversizedMaxLength"] = "1000",
        ["DevSeed:Shipping:OversizedLimits:OversizedMaxWidth"] = "1000",
        ["DevSeed:Shipping:OversizedLimits:OversizedMaxHeight"] = "1000",
        ["DevSeed:Shipping:OversizedLimits:OversizedMaxDimensionSum"] = "3000",
        ["DevSeed:Shipping:WarehouseMethods:0:WarehouseId"] = "1",
        ["DevSeed:Shipping:WarehouseMethods:0:ShippingMethodId"] = "1",
        ["DevSeed:Shipping:WarehouseMethods:1:WarehouseId"] = "1",
        ["DevSeed:Shipping:WarehouseMethods:1:ShippingMethodId"] = "2",
        ["DevSeed:Shipping:WarehouseProviders:0:WarehouseId"] = "1",
        ["DevSeed:Shipping:WarehouseProviders:0:ProviderCode"] = "EasyPost",
        ["DevSeed:Shipping:PackagingSpecs:0:ProductVariantId"] = "1",
        ["DevSeed:Shipping:PackagingSpecs:0:Weight"] = "500",
        ["DevSeed:Shipping:PackagingSpecs:0:Length"] = "20",
        ["DevSeed:Shipping:PackagingSpecs:0:Width"] = "15",
        ["DevSeed:Shipping:PackagingSpecs:0:Height"] = "10",
        ["DevSeed:Shipping:PackagingSpecs:1:ProductVariantId"] = "5",
        ["DevSeed:Shipping:PackagingSpecs:1:Weight"] = "500",
        ["DevSeed:Shipping:PackagingSpecs:1:Length"] = "20",
        ["DevSeed:Shipping:PackagingSpecs:1:Width"] = "15",
        ["DevSeed:Shipping:PackagingSpecs:1:Height"] = "10",
        ["DevSeed:Shipping:ExchangeRates:0:FromCurrency"] = "USD",
        ["DevSeed:Shipping:ExchangeRates:0:ToCurrency"] = "VND",
        ["DevSeed:Shipping:ExchangeRates:0:Rate"] = "25000",
        ["DevSeed:Shipping:ExchangeRates:0:Source"] = "unit test"
    };

    private static DevSeedShippingOptions? Bind(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build()
            .GetSection(DevelopmentShippingConfigSeeder.SectionName).Get<DevSeedShippingOptions>();

    private static async Task<(int Parcel, int Oversized, int Methods, int Specs, int Rates)> CountsAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        return (await db.Set<ParcelSystemConfig>().CountAsync(),
            await db.Set<ShippingSystemConfig>().CountAsync(),
            await db.Set<WarehouseShippingMethod>().CountAsync(),
            await db.Set<PackagingSpec>().CountAsync(),
            await db.Set<ExchangeRate>().CountAsync());
    }

    [Fact]
    public async Task Seeding_twice_creates_each_record_once_and_checkout_then_works()
    {
        await using var app = new AppHarness();
        var options = Bind(TestSeedConfig);

        var first = await app.RunAsync(sp => DevelopmentShippingConfigSeeder.SeedAsync(sp, options, isDevelopment: true));
        var second = await app.RunAsync(sp => DevelopmentShippingConfigSeeder.SeedAsync(sp, options, isDevelopment: true));

        Assert.Equal("parcel limits +1, oversized limits +1, warehouse methods +2, warehouse providers +1, packaging specs +2, exchange rates +1, catalog items +0, locations +0", first.ToString());
        Assert.Equal("parcel limits +0, oversized limits +0, warehouse methods +0, warehouse providers +0, packaging specs +0, exchange rates +0, catalog items +0, locations +0", second.ToString());
        Assert.Equal((1, 1, 2, 2, 1), await CountsAsync(app));

        app.ActAs(3, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        var checkout = await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutMyCartAsync());
        Assert.Equal(125_000m, checkout.TotalShippingFee);
    }

    [Fact]
    public async Task Changed_limits_add_a_version_and_admin_changes_to_links_are_not_overwritten()
    {
        await using var app = new AppHarness();
        await app.RunAsync(sp => DevelopmentShippingConfigSeeder.SeedAsync(sp, Bind(TestSeedConfig), true));

        // Admin tắt method 1 của kho 1; seed chạy lại không bật lại
        await app.RunAsync(sp => sp.GetRequiredService<IShippingConfigService>().SetWarehouseMethodAsync(1, 1, false));
        var changed = new Dictionary<string, string?>(TestSeedConfig) { ["DevSeed:Shipping:ParcelLimits:MaxParcelWeight"] = "20000" };
        var report = await app.RunAsync(sp => DevelopmentShippingConfigSeeder.SeedAsync(sp, Bind(changed), true));

        Assert.Equal(1, report.ParcelLimitsVersions);
        Assert.Equal(0, report.WarehouseMethods);
        var links = await app.RunAsync(sp => sp.GetRequiredService<IShippingConfigService>().GetWarehouseMethodsAsync(1));
        Assert.False(links.Single(x => x.ShippingMethodId == 1).IsActive);
        Assert.Equal(20000m, (await app.RunAsync(sp => sp.GetRequiredService<IShippingConfigService>().GetLimitsAsync())).ParcelLimits!.MaxParcelWeight);
    }

    // Máy mới clone chưa khai khóa của hãng: seed bỏ qua hãng đó (app vẫn khởi động), phần còn lại vẫn được tạo
    [Fact]
    public async Task Carrier_without_credentials_is_skipped_instead_of_stopping_startup()
    {
        await using var app = new AppHarness();
        var config = new Dictionary<string, string?>(TestSeedConfig)
        {
            ["DevSeed:Shipping:WarehouseProviders:1:WarehouseId"] = "1",
            ["DevSeed:Shipping:WarehouseProviders:1:ProviderCode"] = "GHN"
        };

        var report = await app.RunAsync(sp => DevelopmentShippingConfigSeeder.SeedAsync(sp, Bind(config), isDevelopment: true));

        Assert.Equal(["GHN"], report.SkippedProviders);
        Assert.Equal(1, report.WarehouseProviders);
        Assert.EndsWith("carriers without credentials skipped: GHN", report.ToString());
        Assert.Equal((1, 1, 2, 2, 1), await CountsAsync(app));
        var providers = await app.RunAsync(sp => sp.GetRequiredService<IShippingConfigService>().GetWarehouseProvidersAsync(1));
        Assert.DoesNotContain(providers, x => x.ProviderCode == "GHN" && x.UpdatedAt != null);
    }

    [Fact]
    public async Task Nothing_is_seeded_outside_development_or_without_configuration()
    {
        await using var app = new AppHarness();

        await app.RunAsync(sp => DevelopmentShippingConfigSeeder.SeedAsync(sp, Bind(TestSeedConfig), isDevelopment: false));
        await app.RunAsync(sp => DevelopmentShippingConfigSeeder.SeedAsync(sp, Bind([]), isDevelopment: true));

        Assert.Equal((0, 0, 0, 0, 0), await CountsAsync(app));
    }
}
