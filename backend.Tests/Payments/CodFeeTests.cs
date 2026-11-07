using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Payments;

// COD: mặc định shop chịu phí thu hộ; shop đặt được phí khách trả = cố định + ‰ tổng đơn. Phí chỉ khi chọn COD,
// cộng vào tổng, chia vào dòng (hãng thu đủ theo kiện), có dòng riêng trên hóa đơn, không hoàn khi trả hàng.
public class CodFeeTests
{
    private const int CodMethodId = 1;
    private const int VnPayMethodId = 2;

    private static ICheckoutService Checkout(IServiceProvider sp) => sp.GetRequiredService<ICheckoutService>();

    private static async Task SetAsync(AppHarness app, string key, int value)
    {
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>().UpdateAsync(key, value, "test phí COD"));
        app.ActAs(3, "Customer");
    }

    [Fact]
    public void Fee_is_fixed_plus_per_mille_of_the_total()
    {
        Assert.Equal(0m, CodFeeRules.Fee(1_000_000m, 0, 0, "VND"));
        Assert.Equal(10_000m + 5_000m, CodFeeRules.Fee(1_000_000m, 10_000, 5, "VND"));   // 5‰ = 0,5%
        Assert.Equal(1_667m, CodFeeRules.Fee(333_333m, 0, 5, "VND"));
    }

    [Fact]
    public async Task Shop_pays_by_default_and_a_configured_fee_follows_the_payment_choice_into_the_order()
    {
        await using var app = await CodWorkflowTests.CodAppAsync();

        // Mặc định: COD không phí
        var noFee = await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(1, new CheckoutItemDto { Quantity = 1 }));
        Assert.Equal((CodMethodId, 0m), (noFee.PaymentMethodId, noFee.CodFeeAmount));

        await SetAsync(app, BusinessSettingKeys.CodFeeFixed, 10_000);
        await SetAsync(app, BusinessSettingKeys.CodFeePerMille, 5);
        var checkout = await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(1, new CheckoutItemDto { Quantity = 1 }));
        var baseTotal = checkout.TotalPromotionAppliedOrderPrice - checkout.CodFeeAmount;
        Assert.Equal(CodFeeRules.Fee(baseTotal, 10_000, 5, "VND"), checkout.CodFeeAmount);
        Assert.True(checkout.CodFeeAmount > 10_000m);

        // Đổi sang VNPay → mất phí; đổi lại COD → có lại đúng số
        var online = await app.RunAsync(sp => Checkout(sp).ChangePaymentMethodAsync(checkout.CheckoutSessionId, VnPayMethodId));
        Assert.Equal((0m, baseTotal), (online.CodFeeAmount, online.TotalPromotionAppliedOrderPrice));
        var back = await app.RunAsync(sp => Checkout(sp).ChangePaymentMethodAsync(checkout.CheckoutSessionId, CodMethodId));
        Assert.Equal(checkout.TotalPromotionAppliedOrderPrice, back.TotalPromotionAppliedOrderPrice);

        // Tính lại phiên (bật bảo hiểm → tính lại phí ship, khuyến mãi, tổng) giữ đúng tổng = trước phí + phí mới
        var more = await app.RunAsync(sp => Checkout(sp).ChangeShippingInsuranceAsync(checkout.CheckoutSessionId, true));
        Assert.Equal(CodFeeRules.Fee(more.TotalPromotionAppliedOrderPrice - more.CodFeeAmount, 10_000, 5, "VND"), more.CodFeeAmount);

        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));
        await using var db = app.CreateDbContext();
        var order = await db.Set<es.Order>().AsNoTracking().Include(x => x.OrderItems).ThenInclude(x => x.AddOns).SingleAsync(x => x.Id == placed.OrderId);
        Assert.Equal((more.CodFeeAmount, more.TotalPromotionAppliedOrderPrice), (order.CodFeeAmount, order.TotalAmount));
        Assert.Equal(order.CodFeeAmount, order.OrderItems.Sum(x => x.CodFeeAmount));
        // Dòng hóa đơn "Phí thu hộ" và tổng hóa đơn = tổng đơn
        var lines = SalesInvoiceRules.Lines(order.OrderItems, _ => new TaxRate(10m, false, "STD"), new TaxRate(10m, false, "STD"), 0);
        Assert.Equal(order.CodFeeAmount, lines.Single(x => x.Name == SalesInvoiceRules.CodFeeLineName).Amount);
        Assert.Equal(order.TotalAmount, lines.Sum(x => x.Amount));
    }

    // Đổi địa chỉ đơn COD: xét lại điều kiện COD và tính lại phí theo tổng mới, với mức phí đã chốt lúc đặt
    [Fact]
    public async Task Address_change_recalculates_the_fee_with_the_terms_snapshotted_at_placement()
    {
        await using var app = await CodWorkflowTests.CodAppAsync();
        await SetAsync(app, BusinessSettingKeys.CodFeeFixed, 10_000);
        await SetAsync(app, BusinessSettingKeys.CodFeePerMille, 5);
        var checkout = await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(1, new CheckoutItemDto { Quantity = 1 }));
        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));

        int addressId;
        await using (var db = app.CreateDbContext())
        {
            var order = await db.Set<es.Order>().AsNoTracking().SingleAsync(x => x.Id == placed.OrderId);
            Assert.Equal((10_000m, 5), (order.CodFeeFixedAmount, order.CodFeePerMille));
            addressId = (await db.Set<UserAddress>().AsNoTracking().FirstAsync(x => x.UserId == 3)).Id;
        }

        // Admin đổi mức phí sau khi đặt: không áp cho đơn này. Hãng báo giá cao hơn → tổng trước phí đổi → phí ‰ đổi theo
        await SetAsync(app, BusinessSettingKeys.CodFeeFixed, 99_000);
        app.Carrier.RateTemplates = app.Carrier.RateTemplates.Select(x => (x.Service, x.Carrier, x.Rate * 3, x.Days)).ToList();
        await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().ChangeShippingAddressAsync(placed.OrderId, addressId));

        await using (var db = app.CreateDbContext())
        {
            var order = await db.Set<es.Order>().AsNoTracking().Include(x => x.OrderItems).SingleAsync(x => x.Id == placed.OrderId);
            var baseTotal = order.TotalAmount - order.CodFeeAmount;
            Assert.NotEqual(placed.TotalAmount - checkout.CodFeeAmount, baseTotal);
            Assert.Equal(CodFeeRules.Fee(baseTotal, 10_000, 5, "VND"), order.CodFeeAmount);
            Assert.Equal(order.CodFeeAmount, order.OrderItems.Sum(x => x.CodFeeAmount));
            var payment = await db.Set<es.Payment>().AsNoTracking().SingleAsync(x => x.OrderId == order.Id && x.Purpose == PaymentPurpose.Order);
            Assert.Equal(order.TotalAmount, payment.Amount);
        }
    }

    [Fact]
    public async Task Address_change_rechecks_cod_eligibility_with_the_new_total()
    {
        await using var app = await CodWorkflowTests.CodAppAsync();
        var checkout = await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(1, new CheckoutItemDto { Quantity = 1 }));
        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));
        await SetAsync(app, BusinessSettingKeys.CodMaxOrderAmount, 1_000);
        int addressId;
        await using (var db = app.CreateDbContext())
            addressId = (await db.Set<UserAddress>().AsNoTracking().FirstAsync(x => x.UserId == 3)).Id;

        await Assert.ThrowsAsync<BadRequestException>(() =>
            app.RunAsync(sp => sp.GetRequiredService<IOrderService>().ChangeShippingAddressAsync(placed.OrderId, addressId)));
    }

    [Fact]
    public async Task Carrier_collects_the_fee_with_the_parcels()
    {
        await using var app = await CodWorkflowTests.CodAppAsync();
        await SetAsync(app, BusinessSettingKeys.CodFeeFixed, 15_000);
        var (orderId, shipmentId, _) = await CodWorkflowTests.LabelledCodOrderAsync(app);

        await using var db = app.CreateDbContext();
        var order = await db.Set<es.Order>().AsNoTracking().SingleAsync(x => x.Id == orderId);
        Assert.Equal(15_000m, order.CodFeeAmount);
        Assert.Equal(order.TotalAmount, (await db.Set<Parcel>().Where(x => x.CodAmount > 0).ToListAsync()).Sum(x => x.CodAmount!.Value));

        // Màn kho thấy tiền thu hộ từng kiện (in trên nhãn)
        var shipment = await app.RunAsync(sp => sp.GetRequiredService<Ecommerce.Application.Interfaces.Services.IPackingService>()
            .GetShipmentAsync(shipmentId, default));
        Assert.Equal(order.TotalAmount, shipment.Parcels.Sum(x => x.CodAmount ?? 0));
    }
}
