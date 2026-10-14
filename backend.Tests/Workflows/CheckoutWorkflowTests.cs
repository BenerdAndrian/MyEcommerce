using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Luồng thật (DI thật, SQLite có seed) với nhà vận chuyển giả (FakeShippingProvider, rate test 5 USD
// / 12 USD) và tỷ giá fixture 25.000. Seed customer = user 3, cart 1: CartItem 1 (variant 1 x2,
// 18.990.000) và CartItem 2 (variant 5 x1, 25.990.000), cả hai ở kho 1.
public class CheckoutWorkflowTests
{
    private const int CustomerId = 3;
    private const decimal SeedCartSubtotal = 2 * 18_990_000m + 25_990_000m;

    private static async Task<AppHarness> CreateAsync(ShippingFixture parts)
    {
        var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db, parts);
        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        return app;
    }

    [Fact]
    public async Task Cart_checkout_prices_one_shipment_converted_with_the_admin_rate()
    {
        await using var app = await CreateAsync(ShippingFixture.All);

        var checkout = await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutMyCartAsync());

        Assert.Equal(SeedCartSubtotal, checkout.TotalOrderSubtotal);
        // 2 item cùng kho → 1 shipment, method mặc định Economy = rate rẻ nhất 5 USD x 25.000
        Assert.Equal(5m * TestFixtures.TestUsdToVndRate, checkout.TotalShippingFee);
        Assert.Equal(SeedCartSubtotal + checkout.TotalShippingFee, checkout.TotalPromotionAppliedOrderPrice);
        Assert.Single(app.Carrier.RateRequests);

        // COD tắt mặc định (Payments:Cod:ShippingProviders rỗng) → VNPay mặc định
        Assert.Contains(checkout.PaymentMethods, x => x.Code == "COD" && !x.IsAvailable);
        Assert.Contains(checkout.PaymentMethods, x => x.Code == "VNPAY" && x.IsAvailable && x.IsDefault);

        // Session lưu Redis (30 phút) để đặt hàng
        Assert.Contains(app.Redis.Store.Keys, k => k.Contains(checkout.CheckoutSessionId.ToString()));
    }

    // Mỗi dữ liệu cấu hình thiếu → lỗi nghiệp vụ rõ ràng (4xx), không crash và không checkout phí ship 0.
    [Theory]
    [InlineData(ShippingFixture.ShippingSystemConfig)]
    [InlineData(ShippingFixture.ParcelSystemConfig)]
    [InlineData(ShippingFixture.WarehouseShippingMethods)]
    [InlineData(ShippingFixture.PackagingSpecs)]
    [InlineData(ShippingFixture.ExchangeRate)]
    [InlineData(ShippingFixture.WarehouseShippingProviders)]
    public async Task Checkout_fails_closed_when_a_required_config_is_missing(ShippingFixture missing)
    {
        await using var app = await CreateAsync(ShippingFixture.All & ~missing);

        var ex = await Record.ExceptionAsync(() =>
            app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutMyCartAsync()));

        Assert.NotNull(ex);
        Assert.True(ex is BadRequestException or NotFoundException,
            $"{missing}: expected a domain error, got {ex.GetType().Name}: {ex.Message}");
    }

    [Fact]
    public async Task Missing_exchange_rate_never_shows_a_zero_shipping_fee()
    {
        await using var app = await CreateAsync(ShippingFixture.All & ~ShippingFixture.ExchangeRate);

        var ex = await Assert.ThrowsAsync<BadRequestException>(() =>
            app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutMyCartAsync()));

        Assert.Contains("vận chuyển", ex.Message);
        Assert.Empty(app.Redis.Store.Keys.Where(k => k.Contains("checkout", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task A_checkout_session_places_exactly_one_order_and_reserves_stock_once()
    {
        await using var app = await CreateAsync(ShippingFixture.All);
        var checkout = await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutMyCartAsync());

        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString())));

        Assert.Equal(checkout.TotalPromotionAppliedOrderPrice, placed.TotalAmount);
        Assert.Equal("VNPAY", placed.PaymentMethodCode);
        Assert.NotNull(placed.PaymentUrl);

        await using var db = app.CreateDbContext();
        var order = await db.Orders.AsNoTracking().SingleAsync(x => x.Id == placed.OrderId);
        Assert.Equal(OrderFulfillmentStatus.PendingConfirmation, order.OrderFulfillmentStatus);
        Assert.Equal(PaymentStatus.Pending, order.PaymentStatus);
        Assert.Equal(SeedCartSubtotal, order.SubTotal);
        Assert.Equal("VND", order.Currency);
        Assert.Equal(3, await db.Orders.CountAsync()); // 2 seed + 1

        var stock = await db.Stocks.AsNoTracking().Where(x => x.WarehouseID == 1).ToDictionaryAsync(x => x.ProductVariantID);
        Assert.Equal(5 + 2, stock[1].ReservedQuantity); // seed reserved 5
        Assert.Equal(0 + 1, stock[5].ReservedQuantity);

        var shipment = await db.Set<OrderWarehouseShipment>().AsNoTracking().SingleAsync();
        Assert.Equal(5m, shipment.CheckoutOriginalShippingRate);
        Assert.Equal("USD", shipment.CheckoutOriginalShippingCurrency);
        Assert.Equal(TestFixtures.TestUsdToVndRate, shipment.CheckoutExchangeRate);
        Assert.Equal(125_000m, shipment.CheckoutShippingCost);
    }

    [Fact]
    public async Task Checkout_rate_request_carries_the_warehouse_ward_and_province()
    {
        var app = new AppHarness();
        await using var _ = app;
        string ward, province;
        await using (var db = app.CreateDbContext())
        {
            await VietnamLocationSeeder.SeedAsync(db);
            await TestFixtures.AddShippingConfigAsync(db, ShippingFixture.All);
            var w = await db.Set<es.Ward>().Include(x => x.Province).OrderBy(x => x.Id).FirstAsync();
            foreach (var warehouse in db.Set<Warehouse>())
            {
                warehouse.ProvinceId = w.ProvinceId;
                warehouse.WardId = w.Id;
            }
            await db.SaveChangesAsync();
            (ward, province) = (w.FullName, w.Province.FullName);
        }
        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));

        await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutMyCartAsync());

        var from = Assert.Single(app.Carrier.RateRequests).FromAddress;
        Assert.Equal(ward, from.SecondUnitLocation);
        Assert.Equal(province, from.FirstUnitLocation);
    }
}
