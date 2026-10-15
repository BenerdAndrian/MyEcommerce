using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Bảo hiểm vận chuyển do khách chọn ở checkout (s13): báo giá checkout, báo giá lại lúc đặt hàng, báo giá ở kho
// và label khai báo CÙNG giá trị (UnitPrice × số lượng) khi khách chọn; không chọn thì không khai báo (label = 0).
// Trước đây báo giá không khai báo nhưng label bảo hiểm giá trị thực trả → phí GHN lúc tạo đơn > phí khách trả.
public class ShippingInsuranceWorkflowTests
{
    private const int CustomerId = 3;
    private const int AdminId = 1;
    private const int WarehouseId = 1;

    private static ICheckoutService Checkout(IServiceProvider sp) => sp.GetRequiredService<ICheckoutService>();
    private static IPackingService Packing(IServiceProvider sp) => sp.GetRequiredService<IPackingService>();

    private static async Task<(AppHarness App, CheckoutResultDto Checkout)> CheckoutAsync()
    {
        var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);

        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        var checkout = await app.RunAsync(sp => Checkout(sp).CheckoutMyCartAsync());
        return (app, checkout);
    }

    private static List<decimal?> DeclaredValues(AppHarness app) =>
        app.Carrier.RateRequests.SelectMany(r => r.ParcelSpec).Select(p => p.DeclaredValue).ToList();

    // Đặt hàng, IPN thanh toán, admin xác nhận, kho xác nhận đóng gói; carrier kiểu GHN (tạo đơn lúc mua label)
    private static async Task<(int OrderId, int ShipmentId)> PlacePayAndPackAsync(AppHarness app, Guid checkoutSessionId)
    {
        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkoutSessionId.ToString()));

        await using (var db = app.CreateDbContext())
        {
            var payment = await db.Set<es.Payment>().SingleAsync(x => x.OrderId == placed.OrderId && x.AfterSaleId == null);
            payment.PaymentStatus = PaymentStatus.Paid;
            await db.SaveChangesAsync();
        }

        await app.ActAsAdminOperatorAsync(AdminId);
        await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().ConfirmOrderAsync(placed.OrderId));

        var shipmentId = (await app.RunAsync(sp => Packing(sp).GetShipmentsAsync(placed.OrderId, WarehouseId, default))).Single().ShipmentId;
        await app.RunAsync(sp => Packing(sp).ConfirmPackingShipmentAsync(shipmentId, default));
        app.Carrier.CreatesOrdersAtPurchase = true;
        return (placed.OrderId, shipmentId);
    }

    private static async Task<List<decimal>> ExpectedParcelValuesAsync(AppHarness app, int shipmentId)
    {
        await using var db = app.CreateDbContext();
        var parcels = await db.Set<Parcel>().AsNoTracking()
            .Where(x => x.OrderWarehouseShipmentId == shipmentId)
            .Include(x => x.ParcelItems)
            .OrderBy(x => x.Id)
            .ToListAsync();
        var prices = await db.Set<es.OrderItem>().AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.IsGift ? 0m : x.UnitPrice);
        return parcels.Select(p => p.ParcelItems.Sum(i => prices[i.OrderItemId] * i.Quantity)).ToList();
    }

    [Fact]
    public async Task Customer_choice_declares_the_same_value_in_every_quote_and_on_the_label()
    {
        var (app, checkout) = await CheckoutAsync();
        await using var _ = app;

        // Mặc định không mua bảo hiểm: báo giá không khai báo giá trị
        Assert.False(checkout.ShippingInsuranceSelected);
        Assert.Equal(0m, checkout.InsuredValue);
        Assert.NotEmpty(app.Carrier.RateRequests);
        Assert.All(DeclaredValues(app), v => Assert.Null(v));

        // Khách tick checkbox: báo giá lại với giá trị khai báo của từng kiện
        app.Carrier.RateRequests.Clear();
        var insured = await app.RunAsync(sp => Checkout(sp).ChangeShippingInsuranceAsync(checkout.CheckoutSessionId, true));
        var goodsValue = insured.CheckoutItems.Sum(x => x.UnitPrice * x.Quantity);

        Assert.True(insured.ShippingInsuranceSelected);
        Assert.Equal(goodsValue, insured.InsuredValue);
        Assert.NotEmpty(app.Carrier.RateRequests);
        Assert.All(DeclaredValues(app), v => Assert.True(v > 0 && v <= goodsValue));

        // Chọn lại cùng giá trị: không báo giá lại
        var requests = app.Carrier.RateRequests.Count;
        await app.RunAsync(sp => Checkout(sp).ChangeShippingInsuranceAsync(checkout.CheckoutSessionId, true));
        Assert.Equal(requests, app.Carrier.RateRequests.Count);

        // Đặt hàng: báo giá lại cũng khai báo, lựa chọn được lưu trên order
        app.Carrier.RateRequests.Clear();
        var (orderId, shipmentId) = await PlacePayAndPackAsync(app, checkout.CheckoutSessionId);
        Assert.All(DeclaredValues(app), v => Assert.NotNull(v));
        await using (var db = app.CreateDbContext())
            Assert.True((await db.Orders.AsNoTracking().SingleAsync(x => x.Id == orderId)).ShippingInsuranceSelected);

        // Kho báo giá và mua label: cùng giá trị theo từng kiện
        var expected = await ExpectedParcelValuesAsync(app, shipmentId);
        app.Carrier.RateRequests.Clear();
        var rates = await app.RunAsync(sp => Packing(sp).GetRatesAsync(shipmentId, default));
        Assert.Equal(expected, app.Carrier.RateRequests.Single().ParcelSpec.Select(p => p.DeclaredValue!.Value).ToList());

        await app.RunAsync(sp => Packing(sp).BuyLabelAsync(shipmentId, rates.AvailableRates!.Rates.OrderBy(x => x.Rate).First().RateId, default));
        Assert.Equal(expected, app.Carrier.BuyRequests.Single().Details!.Parcels.Select(p => p.DeclaredValue).ToList());
    }

    [Fact]
    public async Task Without_insurance_quotes_declare_nothing_and_the_label_is_uninsured()
    {
        var (app, checkout) = await CheckoutAsync();
        await using var _ = app;

        // Bật rồi tắt: quay về không khai báo
        await app.RunAsync(sp => Checkout(sp).ChangeShippingInsuranceAsync(checkout.CheckoutSessionId, true));
        app.Carrier.RateRequests.Clear();
        var off = await app.RunAsync(sp => Checkout(sp).ChangeShippingInsuranceAsync(checkout.CheckoutSessionId, false));
        Assert.False(off.ShippingInsuranceSelected);
        Assert.Equal(0m, off.InsuredValue);
        Assert.All(DeclaredValues(app), v => Assert.Null(v));

        var (orderId, shipmentId) = await PlacePayAndPackAsync(app, checkout.CheckoutSessionId);
        await using (var db = app.CreateDbContext())
            Assert.False((await db.Orders.AsNoTracking().SingleAsync(x => x.Id == orderId)).ShippingInsuranceSelected);

        app.Carrier.RateRequests.Clear();
        var rates = await app.RunAsync(sp => Packing(sp).GetRatesAsync(shipmentId, default));
        Assert.All(DeclaredValues(app), v => Assert.Null(v));

        await app.RunAsync(sp => Packing(sp).BuyLabelAsync(shipmentId, rates.AvailableRates!.Rates.OrderBy(x => x.Rate).First().RateId, default));
        Assert.All(app.Carrier.BuyRequests.Single().Details!.Parcels, p => Assert.Equal(0m, p.DeclaredValue));
    }

    // s13 (live, order 7): kiện ước tính lúc checkout là Oversized nhưng cảnh báo cho kho có message rỗng
    [Fact]
    public async Task Packing_warnings_always_explain_the_parcel_status()
    {
        var (app, checkout) = await CheckoutAsync();
        await using var _ = app;
        var (_, shipmentId) = await PlacePayAndPackAsync(app, checkout.CheckoutSessionId);

        await using (var db = app.CreateDbContext())
        {
            var parcel = await db.Set<Parcel>().FirstAsync(x => x.OrderWarehouseShipmentId == shipmentId);
            parcel.ParcelEstimationStatus = ParcelEstimateStatus.Oversized;
            parcel.Message = null;
            await db.SaveChangesAsync();
        }

        var orderId = await OrderIdOfShipmentAsync(app, shipmentId);
        var shipments = await app.RunAsync(sp => Packing(sp).GetShipmentsAsync(orderId, WarehouseId, default));
        var warning = Assert.Single(shipments.SelectMany(s => s.Parcels).SelectMany(p => p.Warnings));
        Assert.Equal("Oversized", warning.Code);
        Assert.False(string.IsNullOrWhiteSpace(warning.Message));
    }

    private static async Task<int> OrderIdOfShipmentAsync(AppHarness app, int shipmentId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<OrderWarehouseShipment>().Where(x => x.Id == shipmentId).Select(x => x.OrderWarehouse.OrderId).SingleAsync();
    }

    [Fact]
    public async Task Other_customers_cannot_toggle_insurance_on_my_checkout()
    {
        var (app, checkout) = await CheckoutAsync();
        await using var _ = app;

        app.ActAs(2, "Customer");
        await Assert.ThrowsAnyAsync<Exception>(() => app.RunAsync(sp => Checkout(sp).ChangeShippingInsuranceAsync(checkout.CheckoutSessionId, true)));

        app.ActAs(CustomerId, "Customer");
        Assert.False((await app.RunAsync(sp => Checkout(sp).GetCheckoutAsync(checkout.CheckoutSessionId))).ShippingInsuranceSelected);
    }
}
