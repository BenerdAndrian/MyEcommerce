using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Infrastructure;

// Chạy đúng "DevSeed:Shipping" đã commit trong backend/appsettings.Development.json trên DB test:
// repeatable (lần 2 không tạo gì), không đè dữ liệu đã có, và dữ liệu phủ đủ các loại kiện.
public class CommittedDevSeedTests
{
    // Adapter giả mã "GHN" (seed bật GHN cho kho); không gọi mạng
    private sealed class StubGhn : IShippingProvider
    {
        public string ShippingCode => "GHN";
        public bool SupportsRoute(string fromCountryCode, string toCountryCode) => fromCountryCode == "VN" && toCountryCode == "VN";
        public bool RequiresPreCreatedShipments => false;
        public Task<ShippingRateResponse> GetShippingRatesAsync(CreateShippingRateDto request) => throw new NotSupportedException();
        public Task<ShippingRateResponse> GetMultiParcelShippingRatesAsync(CreateShippingRateDto request) => throw new NotSupportedException();
        public Task<LabelBoughtResult> BuyLabelAsync(BuyLabelRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<LabelBoughtResult> BuyMultiParcelLabelAsync(BuyLabelRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<LabelBoughtResult> LookupPurchasedLabelsAsync(BuyLabelRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<VoidShippingPurchaseResult> VoidMultiShippingPurchaseAsync(ShippingPurchaseVoidRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<VoidShippingPurchaseResult> VoidSingleShippingPurchaseAsync(ShippingPurchaseVoidRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private static DevSeedShippingOptions LoadCommittedSeed()
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "backend", "appsettings.Development.json"));
        Assert.True(File.Exists(path), path);

        return new ConfigurationBuilder().AddJsonFile(path).Build()
            .GetSection(DevelopmentShippingConfigSeeder.SectionName)
            .Get<DevSeedShippingOptions>()!;
    }

    [Fact]
    public async Task Committed_dev_seed_is_repeatable_and_covers_every_parcel_class()
    {
        await using var app = new AppHarness(extraProviders: new StubGhn());
        await using (var db = app.CreateDbContext())
            await VietnamLocationSeeder.SeedAsync(db);

        var options = LoadCommittedSeed();
        // Program.cs chạy seed lúc khởi động: không có user đăng nhập (trước đây làm app crash)
        app.CurrentUser.Anonymous = true;

        var first = await app.RunAsync(sp => DevelopmentShippingConfigSeeder.SeedAsync(sp, options, isDevelopment: true));
        var second = await app.RunAsync(sp => DevelopmentShippingConfigSeeder.SeedAsync(sp, options, isDevelopment: true));

        Assert.Equal(options.CatalogItems.Count, first.CatalogItems);
        Assert.Equal(8, first.Locations);   // 2 kho (tỉnh/phường + SĐT + tọa độ) + 2 địa chỉ demo
        await using (var db = app.CreateDbContext())
            Assert.All(await db.Set<Warehouse>().AsNoTracking().ToListAsync(), w =>
            {
                Assert.False(string.IsNullOrWhiteSpace(w.ContactPhone));
                // Quy tắc user 2026-10-22: kho phải có tọa độ (hỏa tốc)
                Assert.NotNull(w.Latitude);
                Assert.NotNull(w.Longitude);
            });
        Assert.Equal(3, first.WarehouseProviders);
        Assert.Equal(
            "parcel limits +0, oversized limits +0, warehouse methods +0, warehouse providers +0, packaging specs +0, exchange rates +0, catalog items +0, locations +0",
            second.ToString());

        // Mỗi variant 1 packaging spec, không dùng chung 1 kích thước
        await using (var db = app.CreateDbContext())
        {
            var specs = await db.Set<PackagingSpec>().AsNoTracking().Where(x => x.Quantity == 1).ToListAsync();
            Assert.Equal(specs.Count, specs.Select(x => x.ProductVariantId).Distinct().Count());
            Assert.True(specs.Select(x => (x.Weight, x.Length, x.Width, x.Height)).Distinct().Count() >= 8);

            var warehouse = await db.Set<Warehouse>().AsNoTracking().SingleAsync(x => x.Id == 1);
            Assert.NotNull(warehouse.WardId);
            var address = await db.Set<UserAddress>().AsNoTracking().SingleAsync(x => x.Id == 1);
            Assert.Equal("Phường Tân Hưng", address.WardName);

            // Provider chỉ bật ở kho được cấu hình; GHTK (không có adapter) không bật ở đâu
            var links = await db.Set<WarehouseShippingProvider>().AsNoTracking().Include(x => x.ShipmentProvider).ToListAsync();
            Assert.DoesNotContain(links, x => x.ShipmentProvider.ShipmentProviderCode == "GHTK");
            Assert.DoesNotContain(links, x => x.WarehouseId == 2 && x.ShipmentProvider.ShipmentProviderCode == "EasyPost");
        }

        // Phân loại kiện theo ngưỡng nội bộ đã seed
        async Task<(ParcelClassification Class, int Parcels, ParcelEstimateStatus[] Statuses)> ClassifyAsync(string sku, int quantity)
        {
            return await app.RunAsync(async sp =>
            {
                await using var db = app.CreateDbContext();
                var variant = await db.Set<ProductVariants>().AsNoTracking().SingleAsync(x => x.SKU == sku);
                var spec = await db.Set<PackagingSpec>().AsNoTracking().SingleAsync(x => x.ProductVariantId == variant.Id && x.Quantity == 1);
                var system = await db.Set<ShippingSystemConfig>().AsNoTracking().OrderByDescending(x => x.Id).FirstAsync();
                var classification = ShippingMethodIntegrateCalculation.IsOversized(spec, system)
                    ? ParcelClassification.Oversized
                    : ParcelClassification.Normal;

                var parcels = await sp.GetRequiredService<IParcelSplitter>().SplitAsync(
                [
                    new ProductVariantInOrder
                    {
                        ProductVariantId = variant.Id,
                        SKU = sku,
                        Quantity = quantity,
                        PackagingSpec = spec,
                        Classifications = classification,
                        IsRequiredSeparateParcel = variant.IsRequiredSeparateParcel
                    }
                ]);

                return (classification, parcels.Count, parcels.Select(x => x.EstimateStatus).ToArray());
            });
        }

        // Nhỏ, nhiều số lượng: 40 × 3 cm xếp chồng > 80 cm → tách nhiều kiện thường
        var cases = await ClassifyAsync("DEV-CASE-01", 40);
        Assert.Equal(ParcelClassification.Normal, cases.Class);
        Assert.True(cases.Parcels >= 2);
        Assert.All(cases.Statuses, x => Assert.Equal(ParcelEstimateStatus.Normal, x));

        // Sát ngưỡng nội bộ: 1 thùng vừa đủ là kiện thường; 2 thùng (cao 82 cm) phải tách
        Assert.Equal((ParcelClassification.Normal, 1), (await ClassifyAsync("DEV-EDGE-BOX", 1)) is var edge ? (edge.Class, edge.Parcels) : default);
        Assert.Equal(2, (await ClassifyAsync("DEV-EDGE-BOX", 2)).Parcels);

        // Nặng (≥ 15 kg/đơn vị) và cồng kềnh → hàng cồng kềnh nội bộ
        Assert.Equal(ParcelClassification.Oversized, (await ClassifyAsync("DEV-DUMBBELL-15", 1)).Class);
        Assert.Equal(ParcelClassification.Oversized, (await ClassifyAsync("DEV-FRIDGE-90", 1)).Class);

        // Vượt mọi giới hạn kiện nội bộ dù chỉ 1 đơn vị → kiện Oversized (carrier có thể từ chối)
        var wardrobe = await ClassifyAsync("DEV-WARDROBE", 1);
        Assert.Equal(ParcelEstimateStatus.Oversized, Assert.Single(wardrobe.Statuses));
        Assert.False(GhnProvider.WithinCarrierLimits(60_000m, 210m, 60m, 55m)); // vượt giới hạn GHN đã công bố
        Assert.True(GhnProvider.WithinCarrierLimits(45_000m, 190m, 85m, 80m));  // sofa: sát nhưng trong giới hạn GHN
    }
}
