using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Shipping;

// Hỏa tốc (phương thức 3 trong seed: Superfast, MaxDeliveryDates 1, MaxDistance 20 km) chỉ được chào khi
// kho bật phương thức, khoảng cách kho → khách xác định được và trong giới hạn, carrier có rate đạt SLA.
// Tọa độ / rate dưới đây là giá trị test (seed không có tọa độ nên mọi test khác không chạm tới hỏa tốc).
public class SuperFastShippingWorkflowTests
{
    private const int CustomerId = 3;

    // Kho ở trung tâm; khách gần (~1.5 km) hoặc xa (~60 km)
    private const double WarehouseLat = 10.7769, WarehouseLng = 106.7009;
    private const double NearLat = 10.7880, NearLng = 106.6920;
    private const double FarLat = 10.9804, FarLng = 106.6519;

    private static ICheckoutService Checkout(IServiceProvider sp) => sp.GetRequiredService<ICheckoutService>();

    private static async Task<AppHarness> HarnessAsync(double? customerLat, double? customerLng, bool sameDayRate = true)
    {
        var app = new AppHarness();
        await using (var db = app.CreateDbContext())
        {
            await TestFixtures.AddShippingConfigAsync(db);

            foreach (var warehouse in await db.Set<Warehouse>().ToListAsync())
            {
                warehouse.Latitude = WarehouseLat;
                warehouse.Longitude = WarehouseLng;
            }

            foreach (var address in await db.Set<UserAddress>().Where(x => x.UserId == CustomerId).ToListAsync())
            {
                address.Latitude = customerLat;
                address.Longitude = customerLng;
            }

            await db.SaveChangesAsync();
        }

        if (sameDayRate)
            app.Carrier.RateTemplates.Add(("TestSameDay", "TestCarrier", 20.00m, 1));

        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        return app;
    }

    private static ItemShippingMethodDto? SuperFast(CheckoutShipmentCache item) =>
        item.ShippingMethods.SingleOrDefault(x => x.Method == ShippingMethodType.Superfast);

    [Fact]
    public async Task Nearby_customer_is_offered_superfast_priced_by_the_same_day_rate_and_can_place_the_order()
    {
        await using var app = await HarnessAsync(NearLat, NearLng);

        var checkout = await app.RunAsync(sp => Checkout(sp).CheckoutMyCartAsync());
        var item = checkout.Shipments.First();
        var superFast = SuperFast(item);
        Assert.NotNull(superFast);
        Assert.Equal(1, superFast!.MaxDeliveryDays);
        Assert.True(superFast.TotalShippingFee > item.ShippingMethods.Where(x => x.Method != ShippingMethodType.Superfast).Max(x => x.TotalShippingFee));

        var changed = await app.RunAsync(sp => Checkout(sp).ChangeShippingMethodAsync(checkout.CheckoutSessionId,
            new ChangeCheckoutShippingMethodRequest { ProductVariantId = item.ProductVariantId, Method = ShippingMethodType.Superfast }));
        Assert.Equal(ShippingMethodType.Superfast,
            changed.Shipments.Single(x => x.ProductVariantId == item.ProductVariantId).ShippingMethods.Single(x => x.IsSelected).Method);
        Assert.True(changed.TotalShippingFee > checkout.TotalShippingFee);

        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));

        await using var db = app.CreateDbContext();
        var shipments = await db.Set<OrderWarehouseShipment>().AsNoTracking()
            .Where(x => x.OrderWarehouse.OrderId == placed.OrderId)
            .ToListAsync();
        // Shipment của item hỏa tốc giữ snapshot rate 1 ngày đã báo ở checkout
        Assert.Contains(shipments, x =>
            x.CheckoutShippingMethod == ShippingMethodType.Superfast &&
            x.CheckoutService == "TestSameDay" &&
            x.CheckoutDeliveryDays == 1);
        var order = await db.Set<es.Order>().AsNoTracking().SingleAsync(x => x.Id == placed.OrderId);
        Assert.Equal(changed.TotalShippingFee, order.ShippingFee);
    }

    [Theory]
    [InlineData(FarLat, FarLng, true)]      // ngoài MaxDistance 20 km
    [InlineData(null, null, true)]          // không xác định được khoảng cách
    [InlineData(NearLat, NearLng, false)]   // gần nhưng carrier không có rate 1 ngày
    public async Task Superfast_is_not_offered_outside_its_conditions(double? lat, double? lng, bool sameDayRate)
    {
        await using var app = await HarnessAsync(lat, lng, sameDayRate);

        var checkout = await app.RunAsync(sp => Checkout(sp).CheckoutMyCartAsync());

        Assert.All(checkout.Shipments, item => Assert.Null(SuperFast(item)));
        Assert.NotEmpty(checkout.Shipments.First().ShippingMethods);
    }

    [Fact]
    public async Task Superfast_is_not_offered_when_the_admin_turns_the_method_off()
    {
        await using var app = await HarnessAsync(NearLat, NearLng);
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IShippingMethodService>().UpdateShippingMethodDeActiveAsync(3));
        app.ActAs(CustomerId, "Customer");

        var checkout = await app.RunAsync(sp => Checkout(sp).CheckoutMyCartAsync());

        Assert.All(checkout.Shipments, item => Assert.Null(SuperFast(item)));
    }
}
