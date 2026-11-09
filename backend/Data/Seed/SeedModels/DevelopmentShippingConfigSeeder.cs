using Microsoft.Extensions.DependencyInjection;

// Cấu hình checkout/đóng gói cho môi trường Development, đọc từ configuration "DevSeed:Shipping"
// (user-secrets hoặc appsettings.Development.json). Code KHÔNG chứa giá trị nào: không có section →
// không làm gì. Đi qua cùng service với API admin (cùng validate). Chạy lại nhiều lần không tạo trùng:
// - Giới hạn parcel/oversized: thêm phiên bản mới chỉ khi giá trị cấu hình khác phiên bản hiện tại.
// - Phương thức kho, packaging spec, tỷ giá: chỉ tạo khi chưa có (không sửa dữ liệu admin đã chỉnh).
// Chỉ gọi khi IsDevelopment() (Program.cs); tự kiểm tra lại môi trường.
public static class DevelopmentShippingConfigSeeder
{
    public const string SectionName = "DevSeed:Shipping";

    public static async Task<DevSeedShippingReport> SeedAsync(
        IServiceProvider services,
        DevSeedShippingOptions? options,
        bool isDevelopment,
        CancellationToken cancellationToken = default)
    {
        var report = new DevSeedShippingReport();

        if (!isDevelopment || options == null)
            return report;

        // Dữ liệu demo (SKU dev, tỉnh/phường cho kho + địa chỉ demo)
        await DevelopmentCatalogSeeder.SeedAsync(services, options, report, cancellationToken);

        var config = services.GetRequiredService<IShippingConfigService>();
        var current = await config.GetLimitsAsync();

        if (options.ParcelLimits != null &&
            !SameParcelLimits(current.ParcelLimits, options.ParcelLimits))
        {
            await config.SetParcelLimitsAsync(options.ParcelLimits, cancellationToken);
            report.ParcelLimitsVersions++;
        }

        if (options.OversizedLimits != null &&
            !SameOversizedLimits(current.OversizedLimits, options.OversizedLimits))
        {
            await config.SetOversizedLimitsAsync(options.OversizedLimits, cancellationToken);
            report.OversizedLimitsVersions++;
        }

        foreach (var link in options.WarehouseMethods)
        {
            var existing = await config.GetWarehouseMethodsAsync(link.WarehouseId);
            if (existing.Any(x => x.ShippingMethodId == link.ShippingMethodId && x.HasWarehouseSetting))
                continue;

            await config.SetWarehouseMethodAsync(link.WarehouseId, link.ShippingMethodId, true, cancellationToken);
            report.WarehouseMethods++;
        }

        // Kho bật provider: chỉ tạo khi kho chưa có dòng cho provider đó (không đè cấu hình admin).
        // ExternalShopId để trống = shop mặc định của provider (vd. GHN:ShopId trong user-secrets).
        // Máy chưa khai khóa của hãng (clone mới): bỏ qua hãng đó thay vì làm app không khởi động được.
        var adapters = services.GetServices<IShippingProvider>().ToList();
        foreach (var link in options.WarehouseProviders)
        {
            if (!adapters.Any(x => x.IsConfigured && string.Equals(x.ShippingCode, link.ProviderCode, StringComparison.OrdinalIgnoreCase)))
            {
                report.SkippedProviders.Add(link.ProviderCode);
                continue;
            }

            var existing = await config.GetWarehouseProvidersAsync(link.WarehouseId);
            if (existing.Any(x => x.UpdatedAt != null && string.Equals(x.ProviderCode, link.ProviderCode, StringComparison.OrdinalIgnoreCase)))
                continue;

            await config.SetWarehouseProviderAsync(
                link.WarehouseId,
                link.ProviderCode,
                new SetWarehouseShippingProviderDto { IsEnabled = true, ExternalShopId = link.ExternalShopId },
                cancellationToken);
            report.WarehouseProviders++;
        }

        var packagingSpecRepository = services.GetRequiredService<IPackagingSpecRepository>();
        var packagingSpecService = services.GetRequiredService<IPackagingSpecService>();

        foreach (var spec in options.PackagingSpecs)
        {
            var exists = await packagingSpecRepository.GetAllAsync(q => q.Where(x =>
                x.ProductVariantId == spec.ProductVariantId && x.Quantity == 1));
            if (exists.Count > 0)
                continue;

            await packagingSpecService.CreateProductVariantPackagingSpec(
                spec.ProductVariantId,
                new CreatePackagingSpecDto
                {
                    Weight = spec.Weight,
                    Length = spec.Length,
                    Width = spec.Width,
                    Height = spec.Height,
                    Description = "Development seed"
                });
            report.PackagingSpecs++;
        }

        var exchangeRateRepository = services.GetRequiredService<IExchangeRateRepository>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;

        foreach (var rate in options.ExchangeRates)
        {
            var from = CurrencyPrecision.Normalize(rate.FromCurrency);
            var to = CurrencyPrecision.Normalize(rate.ToCurrency);

            if (from.Length != 3 || to.Length != 3 || from == to ||
                rate.Rate <= 0 || string.IsNullOrWhiteSpace(rate.Source))
            {
                throw new InvalidOperationException(
                    $"{SectionName}:ExchangeRates: cần mã ISO 4217, rate > 0 và Source ({from}->{to}).");
            }

            var history = await exchangeRateRepository.GetHistoryAsync(from, to, 1, cancellationToken);
            if (history.Count > 0)
                continue;

            await exchangeRateRepository.AddAsync(new ExchangeRate
            {
                FromCurrency = from,
                ToCurrency = to,
                Rate = rate.Rate,
                Source = $"DevSeed: {rate.Source.Trim()}",
                EffectiveAt = now,
                CreatedAt = now,
                Note = "Development seed; admin cập nhật qua api/admin/exchange-rates"
            });
            await unitOfWork.SaveChangesAsync(cancellationToken);
            report.ExchangeRates++;
        }

        return report;
    }

    private static bool SameParcelLimits(ParcelLimitsDto? a, ParcelLimitsDto b) =>
        a != null &&
        a.MaxParcelWeight == b.MaxParcelWeight &&
        a.MaxParcelLength == b.MaxParcelLength &&
        a.MaxParcelWidth == b.MaxParcelWidth &&
        a.MaxParcelHeight == b.MaxParcelHeight &&
        a.MaxParcelDimensionSum == b.MaxParcelDimensionSum;

    private static bool SameOversizedLimits(OversizedLimitsDto? a, OversizedLimitsDto b) =>
        a != null &&
        a.OversizedMaxWeight == b.OversizedMaxWeight &&
        a.OversizedMaxLength == b.OversizedMaxLength &&
        a.OversizedMaxWidth == b.OversizedMaxWidth &&
        a.OversizedMaxHeight == b.OversizedMaxHeight &&
        a.OversizedMaxDimensionSum == b.OversizedMaxDimensionSum;
}

public class DevSeedShippingOptions
{
    public ParcelLimitsDto? ParcelLimits { get; set; }
    public OversizedLimitsDto? OversizedLimits { get; set; }
    public List<DevSeedWarehouseMethod> WarehouseMethods { get; set; } = [];
    public List<DevSeedWarehouseProvider> WarehouseProviders { get; set; } = [];
    public List<DevSeedPackagingSpec> PackagingSpecs { get; set; } = [];
    public List<DevSeedExchangeRate> ExchangeRates { get; set; } = [];
    public List<DevSeedCatalogItem> CatalogItems { get; set; } = [];
    public List<DevSeedLocation> WarehouseLocations { get; set; } = [];
    public List<DevSeedLocation> AddressWards { get; set; } = [];
}

public class DevSeedWarehouseMethod
{
    public int WarehouseId { get; set; }
    public int ShippingMethodId { get; set; }
}

public class DevSeedWarehouseProvider
{
    public int WarehouseId { get; set; }
    public string ProviderCode { get; set; } = string.Empty;
    public string? ExternalShopId { get; set; }
}

public class DevSeedPackagingSpec
{
    public int ProductVariantId { get; set; }
    public decimal Weight { get; set; }
    public decimal Length { get; set; }
    public decimal Width { get; set; }
    public decimal Height { get; set; }
}

public class DevSeedExchangeRate
{
    public string FromCurrency { get; set; } = string.Empty;
    public string ToCurrency { get; set; } = string.Empty;
    public decimal Rate { get; set; }
    public string Source { get; set; } = string.Empty;
}

public class DevSeedShippingReport
{
    public int ParcelLimitsVersions { get; set; }
    public int OversizedLimitsVersions { get; set; }
    public int WarehouseMethods { get; set; }
    public int WarehouseProviders { get; set; }
    public int PackagingSpecs { get; set; }
    public int ExchangeRates { get; set; }
    public int CatalogItems { get; set; }
    public int Locations { get; set; }
    // Hãng trong DevSeed:Shipping:WarehouseProviders chưa có khóa trên máy này → chưa bật cho kho
    public SortedSet<string> SkippedProviders { get; } = new(StringComparer.OrdinalIgnoreCase);

    public override string ToString() =>
        $"parcel limits +{ParcelLimitsVersions}, oversized limits +{OversizedLimitsVersions}, warehouse methods +{WarehouseMethods}, warehouse providers +{WarehouseProviders}, packaging specs +{PackagingSpecs}, exchange rates +{ExchangeRates}, catalog items +{CatalogItems}, locations +{Locations}"
        + (SkippedProviders.Count > 0 ? $", carriers without credentials skipped: {string.Join(", ", SkippedProviders)}" : "");
}
