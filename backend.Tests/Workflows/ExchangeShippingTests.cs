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

    // Mặc định: chiều gửi về trả trước riêng; kiểm định đạt → MỘT khoản thu gộp (phí gửi hàng đổi, từng kho một dòng);
    // chưa trả thì không giữ tồn / không mua nhãn; tiền hoàn chênh lệch không bị trừ; nhãn đúng giá đã thu → không hoàn gì thêm
    [Fact]
    public async Task Default_customer_prepays_the_return_label_then_one_combined_charge_for_the_replacement()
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
        await ReturnAndInspectAsync(app, afterSaleId, returnShipment);

        // Hoàn chênh lệch = đúng giá trị hàng (phí ship thu riêng, không trừ)
        var afterInspection = await app.RunAsync(sp => Logistics(sp).GetAsync(afterSaleId, default));
        await using (var db = app.CreateDbContext())
            Assert.Equal(-afterInspection.PriceGapAmount!.Value,
                (await db.PaymentRefunds.AsNoTracking().SingleAsync(x => x.AfterSaleId == afterSaleId && x.Reason == PaymentRefundReason.AfterSaleExchangeGap)).Amount);

        // Khoản thu gộp báo ngay lúc kiểm định: một dòng phí gửi từ kho 2
        var charge = Assert.Single(afterInspection.Payments, x => x.Purpose == PaymentPurpose.AfterSaleExchangeCharge);
        Assert.Equal((PaymentStatus.Pending, LabelCost, LabelCost), (charge.Status, charge.Amount, afterInspection.ExchangeChargeAmount));
        var line = Assert.Single(afterInspection.ChargeLines);
        Assert.Equal((AfterSaleChargeKind.ReplacementShipping, 2, LabelCost, charge.PaymentId), (line.Kind, line.WarehouseId!.Value, line.Amount, line.PaymentId));

        // Chưa trả: không tạo vận đơn, không giữ tồn
        var stockBefore = await AfterSaleLogisticsWorkflowTests.StockAsync(app, 3, 2);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default)));
        Assert.Equal(stockBefore, await AfterSaleLogisticsWorkflowTests.StockAsync(app, 3, 2));

        await AfterSaleLogisticsWorkflowTests.PayAfterSaleAsync(app, afterSaleId);
        var tracking = await ShipReplacementAsync(app, afterSaleId);
        Assert.True(await AfterSaleLogisticsWorkflowTests.TrackAsync(app, Assert.Single(tracking), ShipmentStatus.Delivered));
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        await using (var db = app.CreateDbContext())
            Assert.False(await db.PaymentRefunds.AnyAsync(x => x.AfterSaleId == afterSaleId && x.Reason == PaymentRefundReason.AfterSaleChargeOverpaid));
    }

    // Hàng đổi chia 2 kho: một lần thanh toán cho 2 dòng phí gửi; trả xong mua được cả 2 nhãn
    [Fact]
    public async Task Replacement_from_two_warehouses_is_paid_once_with_one_line_per_warehouse()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        await using (var db = app.CreateDbContext())
        {
            var wh2 = await db.Set<es.Stock>().SingleAsync(x => x.ProductVariantID == 3 && x.WarehouseID == 2);
            wh2.OnHand = wh2.ReservedQuantity + 1;
            db.Set<es.Stock>().Add(new es.Stock { ProductVariantID = 3, WarehouseID = 1, OnHand = 1, ReservedQuantity = 0 });
            await db.SaveChangesAsync();
        }

        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(app, orderId, toVariant: 3, quantity: 2, toQuantity: 2);
        await PrepayAndShipReturnAsync(app, afterSaleId);

        var view = await app.RunAsync(sp => Logistics(sp).GetAsync(afterSaleId, default));
        Assert.Equal([1, 2], view.ChargeLines.Select(x => x.WarehouseId!.Value).OrderBy(x => x));
        Assert.All(view.ChargeLines, x => Assert.Equal((AfterSaleChargeKind.ReplacementShipping, 1), (x.Kind, x.Quantity!.Value)));
        var charge = Assert.Single(view.Payments, x => x.Purpose == PaymentPurpose.AfterSaleExchangeCharge);
        Assert.Equal(view.ChargeLines.Sum(x => x.Amount), charge.Amount);

        await AfterSaleLogisticsWorkflowTests.PayAfterSaleAsync(app, afterSaleId);
        Assert.Equal(2, (await ShipReplacementAsync(app, afterSaleId)).Count);
    }

    // Hàng đổi đắt hơn + khách chịu phí gửi: chênh lệch và phí gửi chung MỘT khoản, hai dòng riêng
    [Fact]
    public async Task Pricier_exchange_puts_the_gap_and_the_shipping_in_one_payment()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;

        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(app, orderId, toVariant: 5);
        await PrepayAndShipReturnAsync(app, afterSaleId);

        var view = await app.RunAsync(sp => Logistics(sp).GetAsync(afterSaleId, default));
        Assert.True(view.PriceGapAmount > 0m);
        Assert.DoesNotContain(view.Payments, x => x.Purpose == PaymentPurpose.AfterSalePriceGap);
        var gapLine = Assert.Single(view.ChargeLines, x => x.Kind == AfterSaleChargeKind.PriceGap);
        var shipLine = Assert.Single(view.ChargeLines, x => x.Kind == AfterSaleChargeKind.ReplacementShipping);
        Assert.Equal((view.PriceGapAmount!.Value, LabelCost), (gapLine.Amount, shipLine.Amount));
        Assert.Equal(gapLine.Amount + shipLine.Amount,
            Assert.Single(view.Payments, x => x.Purpose == PaymentPurpose.AfterSaleExchangeCharge).Amount);

        await AfterSaleLogisticsWorkflowTests.PayAfterSaleAsync(app, afterSaleId);
        Assert.Single(await ShipReplacementAsync(app, afterSaleId));
        Assert.True((await app.RunAsync(sp => Logistics(sp).GetAsync(afterSaleId, default))).IsPriceGapProcessed);
    }

    // Giá nhãn lúc mua cao hơn giá đã thu → phần bù (dòng + khoản riêng), chưa trả không mua; nhãn thật rẻ hơn → hoàn phần dư lúc hoàn tất
    [Fact]
    public async Task Higher_rate_needs_a_top_up_and_a_cheaper_label_is_refunded_on_completion()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;

        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(app, orderId, toVariant: 3);
        await PrepayAndShipReturnAsync(app, afterSaleId);
        await AfterSaleLogisticsWorkflowTests.PayAfterSaleAsync(app, afterSaleId);   // khoản gộp: 5 USD

        // Hãng báo 7 USD lúc mua: bù 2 USD
        app.Carrier.RateTemplates = [("TestGround", "TestCarrier", 7.00m, 5)];
        await app.ActAsAdminOperatorAsync(1);
        var created = await app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default));
        var replacement = Assert.Single(created.Shipments, x => x.Purpose == AfterSaleShipmentPurpose.Replacement);
        await Assert.ThrowsAsync<ConflictException>(() => AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, replacement));
        var view = await app.RunAsync(sp => Logistics(sp).GetAsync(afterSaleId, default));
        var topUp = Assert.Single(view.ChargeLines, x => x.Kind == AfterSaleChargeKind.ReplacementShippingTopUp);
        Assert.Equal((2m * TestFixtures.TestUsdToVndRate, replacement.ShipmentId), (topUp.Amount, topUp.ShipmentId!.Value));
        await Assert.ThrowsAsync<ConflictException>(() => AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, replacement));   // chưa trả phần bù
        await AfterSaleLogisticsWorkflowTests.PayAfterSaleAsync(app, afterSaleId);

        // Hãng thu thật 4 USD → đã thu 7, hoàn 3 USD lúc hoàn tất (một lần dù sự kiện chạy lại)
        app.Carrier.LabelRate = 4.00m;
        var tracking = await AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, replacement);
        Assert.True(await AfterSaleLogisticsWorkflowTests.TrackAsync(app, tracking, ShipmentStatus.Delivered));
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        Assert.Equal(0m, await app.RunAsync(sp => Logistics(sp).SettleExchangeChargeOnCompletionAsync(afterSaleId, default)));
        await using var db = app.CreateDbContext();
        var refund = Assert.Single(await db.PaymentRefunds.AsNoTracking()
            .Where(x => x.AfterSaleId == afterSaleId && x.Reason == PaymentRefundReason.AfterSaleChargeOverpaid).ToListAsync());
        Assert.Equal((3m * TestFixtures.TestUsdToVndRate, refund.Amount), (refund.ShippingAmount, 3m * TestFixtures.TestUsdToVndRate));
    }

    private static async Task PrepayAndShipReturnAsync(AppHarness app, int afterSaleId)
    {
        await app.ActAsAdminOperatorAsync(1);
        var returnShipment = Assert.Single((await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(afterSaleId, default))).Shipments);
        await Assert.ThrowsAsync<ConflictException>(() => AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, returnShipment));
        await AfterSaleLogisticsWorkflowTests.PayAfterSaleAsync(app, afterSaleId);
        await ReturnAndInspectAsync(app, afterSaleId, returnShipment);
    }

    private static async Task ReturnAndInspectAsync(AppHarness app, int afterSaleId, AfterSaleShipmentDto returnShipment)
    {
        var tracking = await AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, returnShipment);
        Assert.True(await AfterSaleLogisticsWorkflowTests.TrackAsync(app, tracking, ShipmentStatus.Delivered));
        await app.ActAsAdminOperatorAsync(1);
        await app.RunAsync(sp => Logistics(sp).ReceiveReturnAsync(afterSaleId, null, default));
        await app.RunAsync(sp => sp.GetRequiredService<IAfterSalesService>().ApproveInspection(afterSaleId, "đạt"));
    }

    // Tạo vận đơn hàng đổi + mua nhãn mọi kiện; trả về mã tracking
    private static async Task<List<string>> ShipReplacementAsync(AppHarness app, int afterSaleId)
    {
        await app.ActAsAdminOperatorAsync(1);
        var created = await app.RunAsync(sp => Logistics(sp).CreateReplacementShipmentsAsync(afterSaleId, default));
        var codes = new List<string>();
        foreach (var shipment in created.Shipments.Where(x => x.Purpose == AfterSaleShipmentPurpose.Replacement))
            codes.Add(await AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, shipment));
        return codes;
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
