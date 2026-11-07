using ef;

namespace backend.Tests.Infrastructure;

// GIÁ TRỊ FIXTURE CHỈ DÙNG TRONG TEST. Đây không phải giới hạn của hãng vận chuyển, quy cách đóng gói
// hay tỷ giá thật; chọn số tròn, đủ lớn để không chặn luồng test. Không copy sang seed/cấu hình thật.
[Flags]
public enum ShippingFixture
{
    None = 0,
    ShippingSystemConfig = 1,
    ParcelSystemConfig = 2,
    WarehouseShippingMethods = 4,
    PackagingSpecs = 8,
    ExchangeRate = 16,
    // Kho bật provider (FakeShippingProvider dùng mã "EasyPost", catalog Id 3)
    WarehouseShippingProviders = 32,
    All = 63
}

public static class TestFixtures
{
    public const decimal TestUsdToVndRate = 25_000m;

    // Tên đăng nhập của người dùng đã seed (để kiểm DTO trả tên thay vì chỉ #id)
    public static async Task<string> UserNameAsync(AppHarness app, int userId)
    {
        await using var db = app.CreateDbContext();
        return db.Users.Where(x => x.Id == userId).Select(x => x.UserName).Single();
    }

    public static async Task AddShippingConfigAsync(StoreDbContext db, ShippingFixture parts = ShippingFixture.All, DateTime? now = null)
    {
        var at = now ?? DateTime.UtcNow;

        if (parts.HasFlag(ShippingFixture.ShippingSystemConfig))
        db.Set<ShippingSystemConfig>().Add(new ShippingSystemConfig
        {
            OversizedMaxWeight = 1_000_000m,
            OversizedMaxLength = 1_000m,
            OversizedMaxWidth = 1_000m,
            OversizedMaxHeight = 1_000m,
            OversizedMaxDimensionSum = 3_000m,
            UpdatedAt = at
        });

        if (parts.HasFlag(ShippingFixture.ParcelSystemConfig))
        db.Set<ParcelSystemConfig>().Add(new ParcelSystemConfig
        {
            MaxParcelWeight = 30_000m,
            MaxParcelLength = 150m,
            MaxParcelWidth = 150m,
            MaxParcelHeight = 150m,
            MaxParcelDimensionSum = 300m,
            UpdatedAt = at
        });

        if (parts.HasFlag(ShippingFixture.WarehouseShippingMethods))
        foreach (var warehouseId in new[] { 1, 2 })
        foreach (var methodId in new[] { 1, 2, 3 })
            db.Set<WarehouseShippingMethod>().Add(new WarehouseShippingMethod
            {
                WarehouseId = warehouseId,
                ShippingMethodId = methodId,
                IsActive = true
            });

        if (parts.HasFlag(ShippingFixture.PackagingSpecs))
        foreach (var variantId in new[] { 1, 2, 3, 4, 5 })
            db.Set<PackagingSpec>().Add(new PackagingSpec
            {
                ProductVariantId = variantId,
                Quantity = 1,
                Weight = 500m,
                Length = 20m,
                Width = 15m,
                Height = 10m,
                IsActive = true
            });

        if (parts.HasFlag(ShippingFixture.ExchangeRate))
        db.Set<ExchangeRate>().Add(new ExchangeRate
        {
            FromCurrency = "USD",
            ToCurrency = "VND",
            Rate = TestUsdToVndRate,
            Source = "test fixture",
            EffectiveAt = at.AddMinutes(-5),
            CreatedAt = at.AddMinutes(-5)
        });

        if (parts.HasFlag(ShippingFixture.WarehouseShippingProviders))
        foreach (var warehouseId in new[] { 1, 2 })
            db.Set<WarehouseShippingProvider>().Add(new WarehouseShippingProvider
            {
                WarehouseId = warehouseId,
                ShipmentProviderId = 3,
                IsEnabled = true,
                UpdatedAt = at
            });

        await db.SaveChangesAsync();
    }
}
