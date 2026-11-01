using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Phí ship khi đổi hàng vì đổi ý (user 2026-11-01): shop chọn ai trả (AfterSales.ChangeOfMindExchangeShipping, mặc định khách cả hai chiều);
// nhãn không bao giờ được mua khi phần khách phải trả chưa thanh toán. Hàng lỗi / giao nhầm: shop luôn chịu.
public class ExchangeShippingTests
{
    private static readonly decimal LabelCost = 5m * TestFixtures.TestUsdToVndRate;   // rate rẻ nhất của carrier giả

    private static IAfterSaleLogisticsService Logistics(IServiceProvider sp) => sp.GetRequiredService<IAfterSaleLogisticsService>();

    internal static async Task SetPayerAsync(AppHarness app, ExchangeShippingPayer payer)
    {
        await using var db = app.CreateDbContext();
        var value = ((int)payer).ToString();
        var row = await db.Set<BusinessSetting>().SingleOrDefaultAsync(x => x.Key == BusinessSettingKeys.AfterSalesChangeOfMindExchangeShipping);
        if (row is null)
            db.Set<BusinessSetting>().Add(new() { Key = BusinessSettingKeys.AfterSalesChangeOfMindExchangeShipping, Value = value, UpdatedAt = DateTime.UtcNow });
        else
            row.Value = value;
        await db.SaveChangesAsync();
    }

    [Theory]
    [InlineData(ExchangeReason.MindChange, ExchangeShippingPayer.CustomerPaysBoth, true, true, true)]
    [InlineData(ExchangeReason.MindChange, ExchangeShippingPayer.CustomerPaysBoth, false, true, false)]   // mang tới cửa hàng: hàng đổi không qua hãng của khách
    [InlineData(ExchangeReason.MindChange, ExchangeShippingPayer.CustomerPaysReturn, true, true, false)]
    [InlineData(ExchangeReason.MindChange, ExchangeShippingPayer.Shop, true, false, false)]
    [InlineData(ExchangeReason.SpoiledProduct, ExchangeShippingPayer.CustomerPaysBoth, true, false, false)]
    [InlineData(ExchangeReason.ProductMismatch, ExchangeShippingPayer.CustomerPaysBoth, true, false, false)]
    public void Payer_rules(ExchangeReason reason, ExchangeShippingPayer payer, bool byCarrier, bool paysReturn, bool paysReplacement) =>
        Assert.Equal((paysReturn, paysReplacement),
            (ExchangeShippingRules.CustomerPaysReturn(reason, payer), ExchangeShippingRules.CustomerPaysReplacement(reason, payer, byCarrier)));

    [Theory]
    [InlineData(2, ExchangeShippingPayer.CustomerPaysBoth)]
    [InlineData(0, ExchangeShippingPayer.Shop)]
    [InlineData(9, ExchangeShippingPayer.CustomerPaysBoth)]   // giá trị lạ → mặc định
    public void Setting_maps_to_payer(int value, ExchangeShippingPayer expected) =>
        Assert.Equal(expected, ExchangeShippingRules.FromSetting(value));

    [Fact]
    public void Amount_due_never_goes_negative()
    {
        Assert.Equal(30m, ExchangeShippingRules.AmountDue(30m, 0m));
        Assert.Equal(0m, ExchangeShippingRules.AmountDue(30m, 100m));
    }

    // Mặc định: khách trả trước phí nhãn thật ở cả hai chiều; trước khi trả, nhãn không được mua; tiền hoàn chênh lệch không bị trừ
    [Fact]
    public async Task Default_customer_prepays_both_labels_before_they_are_bought()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;

        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(app, orderId, toVariant: 3);   // hàng rẻ hơn
        var view = await app.RunAsync(sp => Logistics(sp).GetAsync(afterSaleId, default));
        Assert.True(view.CustomerPaysReturnShipping);
        Assert.True(view.CustomerPaysReplacementShipping);
        Assert.Equal(LabelCost, view.ReturnShippingQuote);

        // Chiều gửi về: 409 + khoản VNPay đúng phí nhãn; nhãn chưa mua
        await app.ActAsAdminOperatorAsync(1);
        var prepared = await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(afterSaleId, default));
        var returnShipment = Assert.Single(prepared.Shipments);
        await Assert.ThrowsAsync<ConflictException>(() => AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, returnShipment));
        Assert.Null(await TrackingCodeAsync(app, returnShipment.ShipmentId));
        var due = Assert.Single((await app.RunAsync(sp => Logistics(sp).GetAsync(afterSaleId, default))).Payments);
        Assert.Equal((PaymentPurpose.AfterSaleReturnShippingDifference, PaymentStatus.Pending, LabelCost), (due.Purpose, due.Status, due.Amount));
        await Assert.ThrowsAsync<ConflictException>(() => AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, returnShipment));   // vẫn chưa trả

        await AfterSaleLogisticsWorkflowTests.PayAfterSaleAsync(app, afterSaleId);
        var tracking = await AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, returnShipment);
        Assert.True(await AfterSaleLogisticsWorkflowTests.TrackAsync(app, tracking, ShipmentStatus.Delivered));
        await app.ActAsAdminOperatorAsync(1);
        await app.RunAsync(sp => Logistics(sp).ReceiveReturnAsync(afterSaleId, null, default));
        await app.RunAsync(sp => sp.GetRequiredService<IAfterSalesService>().ApproveInspection(afterSaleId, "đạt"));

        // Hoàn chênh lệch = đúng giá trị hàng (phí ship đã thu riêng, không trừ thêm)
        var gap = (await app.RunAsync(sp => Logistics(sp).GetAsync(afterSaleId, default))).PriceGapAmount!.Value;
        await using (var db = app.CreateDbContext())
            Assert.Equal(-gap, (await db.PaymentRefunds.AsNoTracking().SingleAsync(x => x.AfterSaleId == afterSaleId)).Amount);

        // Chiều gửi hàng đổi: 409 + khoản riêng; trả xong mới mua được
        var created = await app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default));
        var replacement = Assert.Single(created.Shipments, x => x.Purpose == AfterSaleShipmentPurpose.Replacement);
        await Assert.ThrowsAsync<ConflictException>(() => AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, replacement));
        Assert.Null(await TrackingCodeAsync(app, replacement.ShipmentId));
        var shipping = Assert.Single((await app.RunAsync(sp => Logistics(sp).GetAsync(afterSaleId, default))).Payments,
            x => x.Purpose == PaymentPurpose.AfterSaleReplacementShipping);
        Assert.Equal((PaymentStatus.Pending, LabelCost), (shipping.Status, shipping.Amount));

        await AfterSaleLogisticsWorkflowTests.PayAfterSaleAsync(app, afterSaleId);
        Assert.NotNull(await AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, replacement));
    }

    [Fact]
    public async Task Customer_pays_return_only_lets_the_replacement_label_through()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        await SetPayerAsync(app, ExchangeShippingPayer.CustomerPaysReturn);

        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(app, orderId, toVariant: 3);
        await app.ActAsAdminOperatorAsync(1);
        var returnShipment = Assert.Single((await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(afterSaleId, default))).Shipments);
        await Assert.ThrowsAsync<ConflictException>(() => AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, returnShipment));
        await AfterSaleLogisticsWorkflowTests.PayAfterSaleAsync(app, afterSaleId);
        var tracking = await AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, returnShipment);
        Assert.True(await AfterSaleLogisticsWorkflowTests.TrackAsync(app, tracking, ShipmentStatus.Delivered));
        await app.ActAsAdminOperatorAsync(1);
        await app.RunAsync(sp => Logistics(sp).ReceiveReturnAsync(afterSaleId, null, default));
        await app.RunAsync(sp => sp.GetRequiredService<IAfterSalesService>().ApproveInspection(afterSaleId, "đạt"));

        var created = await app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default));
        Assert.False(created.CustomerPaysReplacementShipping);
        Assert.NotNull(await AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app,
            Assert.Single(created.Shipments, x => x.Purpose == AfterSaleShipmentPurpose.Replacement)));
    }

    [Theory]
    [InlineData(ExchangeReason.SpoiledProduct, ExchangeShippingPayer.CustomerPaysBoth)]   // lỗi của shop: luôn shop chịu
    [InlineData(ExchangeReason.MindChange, ExchangeShippingPayer.Shop)]
    public async Task Shop_paid_exchange_buys_the_return_label_without_a_customer_payment(ExchangeReason reason, ExchangeShippingPayer payer)
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        await SetPayerAsync(app, payer);

        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(app, orderId, toVariant: 3, reason: reason);
        var view = await app.RunAsync(sp => Logistics(sp).GetAsync(afterSaleId, default));
        Assert.Equal((false, false, (decimal?)null), (view.CustomerPaysReturnShipping, view.CustomerPaysReplacementShipping, view.ReturnShippingQuote));
        await app.ActAsAdminOperatorAsync(1);
        var returnShipment = Assert.Single((await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(afterSaleId, default))).Shipments);
        Assert.NotNull(await AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, returnShipment));
        Assert.Empty((await app.RunAsync(sp => Logistics(sp).GetAsync(afterSaleId, default))).Payments);
    }

    private static async Task<string?> TrackingCodeAsync(AppHarness app, int shipmentId)
    {
        await using var db = app.CreateDbContext();
        return (await db.Set<OrderWarehouseShipment>().AsNoTracking().SingleAsync(x => x.Id == shipmentId)).TrackingCode;
    }
}
