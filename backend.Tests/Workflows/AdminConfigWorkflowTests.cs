using backend.Tests.Infrastructure;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Cấu hình admin cần để checkout chạy trên DB mới, nhập qua service thật (như API admin).
// Số dùng ở đây là giá trị test, không phải cấu hình nghiệp vụ.
public class AdminConfigWorkflowTests
{
    [Fact]
    public async Task Packaging_spec_created_by_admin_is_persisted_active_and_unique_per_quantity()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        var dto = new CreatePackagingSpecDto { Weight = 500m, Length = 20m, Width = 15m, Height = 10m };

        await app.RunAsync(sp => sp.GetRequiredService<IPackagingSpecService>().CreateProductVariantPackagingSpec(1, dto));

        await using (var db = app.CreateDbContext())
        {
            var spec = await db.Set<PackagingSpec>().AsNoTracking().SingleAsync(x => x.ProductVariantId == 1);
            Assert.True(spec.IsActive);
            Assert.Equal(1, spec.Quantity);
            Assert.Equal(500m, spec.Weight);
        }

        // Spec đơn vị (Quantity 1) thứ 2 cho cùng variant → lỗi nghiệp vụ, không phải lỗi DB 500
        await Assert.ThrowsAsync<ConflictException>(() =>
            app.RunAsync(sp => sp.GetRequiredService<IPackagingSpecService>().CreateProductVariantPackagingSpec(1, dto)));
        await Assert.ThrowsAsync<BadRequestException>(() =>
            app.RunAsync(sp => sp.GetRequiredService<IPackagingSpecService>().CreateProductVariantPackagingSpec(2,
                new CreatePackagingSpecDto { Weight = 0m, Length = 20m, Width = 15m, Height = 10m })));
    }

    [Fact]
    public async Task Shipping_limits_are_append_only_and_warehouse_methods_upsert()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        var config = (IServiceProvider sp) => sp.GetRequiredService<IShippingConfigService>();

        Assert.Null((await app.RunAsync(sp => config(sp).GetLimitsAsync())).ParcelLimits);

        await app.RunAsync(sp => config(sp).SetParcelLimitsAsync(new ParcelLimitsDto
            { MaxParcelWeight = 1000m, MaxParcelLength = 50m, MaxParcelWidth = 50m, MaxParcelHeight = 50m, MaxParcelDimensionSum = 120m }));
        var second = await app.RunAsync(sp => config(sp).SetParcelLimitsAsync(new ParcelLimitsDto
            { MaxParcelWeight = 2000m, MaxParcelLength = 50m, MaxParcelWidth = 50m, MaxParcelHeight = 50m, MaxParcelDimensionSum = 120m }));

        Assert.Equal(2000m, second.ParcelLimits!.MaxParcelWeight);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => config(sp).SetOversizedLimitsAsync(new OversizedLimitsDto())));

        await app.RunAsync(sp => config(sp).SetWarehouseMethodAsync(1, 1, true));
        await app.RunAsync(sp => config(sp).SetWarehouseMethodAsync(1, 1, false));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => config(sp).SetWarehouseMethodAsync(99, 1, true)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => config(sp).SetWarehouseMethodAsync(1, 99, true)));

        var methods = await app.RunAsync(sp => config(sp).GetWarehouseMethodsAsync(1));
        Assert.False(methods.Single(x => x.ShippingMethodId == 1).IsActive);
        // Kho chưa cấu hình phương thức nào (vd. kho cửa hàng): vẫn liệt kê mọi phương thức đang dùng, ở trạng thái tắt
        var unconfigured = await app.RunAsync(sp => config(sp).GetWarehouseMethodsAsync(2));
        Assert.NotEmpty(unconfigured);
        Assert.All(unconfigured, x => Assert.False(x.IsActive || x.HasWarehouseSetting));
        Assert.Equal(methods.Select(x => x.ShippingMethodId).Order(), unconfigured.Select(x => x.ShippingMethodId).Order());
        Assert.DoesNotContain(unconfigured, x => x.ShipmentMethodType == ShippingMethodType.StorePickup);
        await using (var methodsDb = app.CreateDbContext())
        {
            var pickupId = await methodsDb.Set<ShippingMethod>().Where(x => x.ShipmentMethodType == ShippingMethodType.StorePickup).Select(x => x.Id).FirstAsync();
            await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => config(sp).SetWarehouseMethodAsync(2, pickupId, true)));
        }

        await using var db = app.CreateDbContext();
        Assert.Equal(2, await db.Set<ParcelSystemConfig>().CountAsync());
    }

    // Toàn bộ cấu hình nhập qua service admin (không fixture trực tiếp vào DB) → checkout chạy được
    [Fact]
    public async Task Checkout_works_once_admin_entered_all_required_config_through_services()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        await app.RunAsync(async sp =>
        {
            var config = sp.GetRequiredService<IShippingConfigService>();
            await config.SetParcelLimitsAsync(new ParcelLimitsDto
                { MaxParcelWeight = 30_000m, MaxParcelLength = 150m, MaxParcelWidth = 150m, MaxParcelHeight = 150m, MaxParcelDimensionSum = 300m });
            await config.SetOversizedLimitsAsync(new OversizedLimitsDto
                { OversizedMaxWeight = 1_000_000m, OversizedMaxLength = 1_000m, OversizedMaxWidth = 1_000m, OversizedMaxHeight = 1_000m, OversizedMaxDimensionSum = 3_000m });
            foreach (var methodId in new[] { 1, 2, 3 })
                await config.SetWarehouseMethodAsync(1, methodId, true);
            // Không có provider bật cho kho → không có rate (không suy ra từ danh mục)
            await config.SetWarehouseProviderAsync(1, "EasyPost", new SetWarehouseShippingProviderDto { IsEnabled = true });
        });
        foreach (var variantId in new[] { 1, 5 })
            await app.RunAsync(sp => sp.GetRequiredService<IPackagingSpecService>().CreateProductVariantPackagingSpec(variantId,
                new CreatePackagingSpecDto { Weight = 500m, Length = 20m, Width = 15m, Height = 10m }));
        await app.RunAsync(sp => sp.GetRequiredService<IExchangeRateService>().CreateAsync(new CreateExchangeRateDto
            { FromCurrency = "USD", ToCurrency = "VND", Rate = TestFixtures.TestUsdToVndRate, Source = "test" }));

        app.ActAs(3, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        var checkout = await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutMyCartAsync());

        Assert.Equal(5m * TestFixtures.TestUsdToVndRate, checkout.TotalShippingFee);
    }
}
