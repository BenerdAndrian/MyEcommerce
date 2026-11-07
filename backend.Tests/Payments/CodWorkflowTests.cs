using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Payments;

// COD (design/cod.md, user duyệt 2026-11-06): chỉ khi mọi kiện đi hãng thu hộ, tổng đơn ≤ hạn mức, khách chưa bom hàng đủ số lần;
// mỗi kiện gửi hãng đúng phần tiền khách phải trả, cộng lại = tổng đơn.
public class CodWorkflowTests
{
    private const int CustomerId = 3;
    private const int CodMethodId = 1;     // seed: Thanh toán khi nhận hàng (COD)
    private const int VnPayMethodId = 2;

    // Hãng giả của harness có mã "EasyPost" → cấu hình nó là hãng thu hộ
    internal static async Task<AppHarness> CodAppAsync(Action<IServiceCollection>? services = null)
    {
        var config = new Dictionary<string, string?> { ["Payments:Cod:ShippingProviders:0"] = "EasyPost" };
        var app = services == null ? new AppHarness(config) : AppHarness.WithServices(config, services);
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);
        // Hàng mẫu đắt hơn hạn mức mặc định 5 triệu: bỏ hạn mức (test hạn mức đặt lại riêng)
        await SetAsync(app, BusinessSettingKeys.CodMaxOrderAmount, 0);
        return app;
    }

    private static ICheckoutService Checkout(IServiceProvider sp) => sp.GetRequiredService<ICheckoutService>();
    private static IPackingService Packing(IServiceProvider sp) => sp.GetRequiredService<IPackingService>();

    private static async Task SetAsync(AppHarness app, string key, int value)
    {
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>().UpdateAsync(key, value, "test COD"));
        app.ActAs(CustomerId, "Customer");
    }

    // Đơn COD (giỏ seed: variant 1 + 2), admin xác nhận, đóng gói, mua vận đơn → (đơn, shipment, mã vận đơn)
    internal static async Task<(int OrderId, int ShipmentId, string TrackingNumber)> LabelledCodOrderAsync(AppHarness app)
    {
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        var checkout = await app.RunAsync(sp => Checkout(sp).CheckoutMyCartAsync());
        Assert.Equal(CodMethodId, checkout.PaymentMethodId);
        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));
        await app.ActAsAdminOperatorAsync(1);
        await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().ConfirmOrderAsync(placed.OrderId));
        var shipmentId = (await app.RunAsync(sp => Packing(sp).GetShipmentsAsync(placed.OrderId, 1, default))).Single().ShipmentId;
        await app.RunAsync(sp => Packing(sp).ConfirmPackingShipmentAsync(shipmentId, default));
        var rates = await app.RunAsync(sp => Packing(sp).GetRatesAsync(shipmentId, default));
        await app.RunAsync(sp => Packing(sp).BuyLabelAsync(shipmentId, rates.AvailableRates!.Rates.OrderBy(x => x.Rate).First().RateId, default));
        await using var db = app.CreateDbContext();
        var tracking = await db.Set<OrderWarehouseShipmentParcelProvider>().AsNoTracking()
            .Where(x => x.Parcel.OrderWarehouseShipmentId == shipmentId).Select(x => x.TrackingNumber!).FirstAsync();
        return (placed.OrderId, shipmentId, tracking);
    }

    [Fact]
    public async Task Cod_order_sends_each_parcel_its_share_and_the_parcels_add_up_to_the_order_total()
    {
        await using var app = await CodAppAsync();
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        var checkout = await app.RunAsync(sp => Checkout(sp).CheckoutMyCartAsync());

        var cod = checkout.PaymentMethods.Single(x => x.PaymentMethodId == CodMethodId);
        Assert.Equal((true, true, (string?)null), (cod.IsCod, cod.IsAvailable, cod.UnavailableReason));
        Assert.Equal(CodMethodId, checkout.PaymentMethodId);   // COD mặc định khi dùng được

        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));
        Assert.Null(placed.PaymentUrl);

        await app.ActAsAdminOperatorAsync(1);
        await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().ConfirmOrderAsync(placed.OrderId));
        var shipmentId = (await app.RunAsync(sp => Packing(sp).GetShipmentsAsync(placed.OrderId, 1, default))).Single().ShipmentId;
        await app.RunAsync(sp => Packing(sp).ConfirmPackingShipmentAsync(shipmentId, default));
        var rates = await app.RunAsync(sp => Packing(sp).GetRatesAsync(shipmentId, default));
        await app.RunAsync(sp => Packing(sp).BuyLabelAsync(shipmentId, rates.AvailableRates!.Rates.OrderBy(x => x.Rate).First().RateId, default));

        await using var db = app.CreateDbContext();
        var order = await db.Set<es.Order>().AsNoTracking().SingleAsync(x => x.Id == placed.OrderId);
        var parcels = await db.Set<Parcel>().AsNoTracking().Where(x => x.OrderWarehouseShipmentId == shipmentId).ToListAsync();
        Assert.All(parcels, x => Assert.True(x.CodAmount > 0));
        Assert.Equal(order.TotalAmount, parcels.Sum(x => x.CodAmount!.Value));

        var sent = app.Carrier.BuyRequests.Last().Details!;
        Assert.Equal(order.TotalAmount, sent.CodAmount);
        Assert.Equal(parcels.OrderBy(x => x.Id).Select(x => x.CodAmount!.Value), sent.Parcels.OrderBy(x => x.ParcelId).Select(x => x.CodAmount));
    }

    [Fact]
    public async Task Cap_and_refusals_turn_cod_off_with_a_reason_until_an_admin_reopens_it()
    {
        await using var app = await CodAppAsync();

        // Vượt hạn mức → COD tắt, phiên về VNPay, chọn lại COD bị từ chối kèm lý do
        await SetAsync(app, BusinessSettingKeys.CodMaxOrderAmount, 1);
        var checkout = await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(1, new CheckoutItemDto { Quantity = 1 }));
        var cod = checkout.PaymentMethods.Single(x => x.IsCod);
        Assert.False(cod.IsAvailable);
        Assert.Contains("cần thanh toán trước", cod.UnavailableReason);
        Assert.Equal(VnPayMethodId, checkout.PaymentMethodId);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Checkout(sp).ChangePaymentMethodAsync(checkout.CheckoutSessionId, CodMethodId)));

        // Bỏ hạn mức; khách đã bom 2 đơn COD trong 180 ngày → tắt
        await SetAsync(app, BusinessSettingKeys.CodMaxOrderAmount, 0);
        await using (var db = app.CreateDbContext())
        {
            db.AddRange(
                new CodRefusal { UserId = CustomerId, OrderId = 9001, RecordedAt = DateTime.UtcNow.AddDays(-10), RecordedByUserId = 1 },
                new CodRefusal { UserId = CustomerId, OrderId = 9002, RecordedAt = DateTime.UtcNow.AddDays(-1), RecordedByUserId = 1 },
                new CodRefusal { UserId = CustomerId, OrderId = 9003, RecordedAt = DateTime.UtcNow.AddDays(-400), RecordedByUserId = 1 });
            await db.SaveChangesAsync();
        }
        checkout = await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(1, new CheckoutItemDto { Quantity = 1 }));
        Assert.Equal(CodEligibilityRules.RefusedMessage, checkout.PaymentMethods.Single(x => x.IsCod).UnavailableReason);

        // Admin mở lại (lý do bắt buộc) → lần cũ không còn tính
        app.ActAs(1, "Admin");
        Assert.Equal(2, await app.RunAsync(sp => sp.GetRequiredService<ICodRefusals>().CountAsync(CustomerId)));   // dòng 400 ngày trước không tính
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => ActivatorUtilities.CreateInstance<CodAdminController>(sp).Reset(CustomerId, new CodResetRequest { Reason = "" }, default)));
        await app.RunAsync(sp => ActivatorUtilities.CreateInstance<CodAdminController>(sp).Reset(CustomerId, new CodResetRequest { Reason = "Khách gọi xác nhận, đổi địa chỉ" }, default));
        app.ActAs(CustomerId, "Customer");
        checkout = await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(1, new CheckoutItemDto { Quantity = 1 }));
        Assert.True(checkout.PaymentMethods.Single(x => x.IsCod).IsAvailable);
        Assert.Equal(CodMethodId, checkout.PaymentMethodId);
    }

    [Fact]
    public async Task Refusal_is_recorded_once_and_only_for_cod_orders()
    {
        await using var app = await CodAppAsync();
        var checkout = await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(1, new CheckoutItemDto { Quantity = 1 }));
        var codOrder = (await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()))).OrderId;
        checkout = await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(2, new CheckoutItemDto { Quantity = 1 }));
        await app.RunAsync(sp => Checkout(sp).ChangePaymentMethodAsync(checkout.CheckoutSessionId, VnPayMethodId));
        var paidOnline = (await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()))).OrderId;

        foreach (var orderId in new[] { codOrder, codOrder, paidOnline })
            await app.RunAsync(async sp =>
            {
                await sp.GetRequiredService<ICodRefusals>().RecordIfCodAsync(orderId, CustomerId, 1);
                await sp.GetRequiredService<ef.StoreDbContext>().SaveChangesAsync();
            });

        Assert.Equal(1, await app.RunAsync(sp => sp.GetRequiredService<ICodRefusals>().CountAsync(CustomerId)));
    }
}
