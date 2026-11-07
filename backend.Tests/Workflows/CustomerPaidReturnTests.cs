using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Trả hàng vì lý do phía khách (user 2026-11-01, design/change-of-mind-returns.md): đổi ý / không giống hình.
// Khách chịu phí gửi trả (trừ vào tiền hoàn; vượt thì trả trước phần chênh), không hoàn phí ship lượt giao, hạn riêng,
// cờ sản phẩm, đạt kiểm định → nhập lại kho; tự gửi / mang tới cửa hàng không bị trừ.
public class CustomerPaidReturnTests
{
    private const int CustomerId = 3;
    private const int AdminId = 1;

    private static IAfterSalesService AfterSales(IServiceProvider sp) => sp.GetRequiredService<IAfterSalesService>();
    private static IAfterSaleLogisticsService Logistics(IServiceProvider sp) => sp.GetRequiredService<IAfterSaleLogisticsService>();

    private static async Task<int> OrderItemIdAsync(AppHarness app, int orderId)
    {
        await using var db = app.CreateDbContext();
        return (await db.OrderItems.AsNoTracking().SingleAsync(x => x.OrderID == orderId && x.ProductVariantID == 1)).Id;
    }

    private static async Task<AfterSaleDetailDto> RequestAsync(AppHarness app, int orderId, ReturnReason reason,
        ReturnMethod method = ReturnMethod.Carrier, bool payDifference = false, int quantity = 1)
    {
        var orderItemId = await OrderItemIdAsync(app, orderId);
        app.ActAs(CustomerId, "Customer");
        return await app.RunAsync(sp => AfterSales(sp).CreateReturnRequestAsync(new ReturnRequestModel
        {
            OrderId = orderId, OrderItemId = orderItemId, ProductVariantId = 1, Quantity = quantity, Reason = reason,
            PickUpAddressId = 1, ReturnMethod = method, PayShippingDifference = payDifference, ImageFiles = []
        }, default));
    }

    private static async Task ApproveAsync(AppHarness app, int afterSaleId)
    {
        await app.ActAsAdminOperatorAsync(AdminId);
        await app.RunAsync(sp => AfterSales(sp).ApproveAfterSalesRequestAsync(afterSaleId, default));
    }

    // Kho nhận + kiểm định đạt (ghi nghĩa vụ hoàn)
    private static async Task InspectPassAsync(AppHarness app, int afterSaleId)
    {
        await app.ActAsAdminOperatorAsync(AdminId);
        await app.RunAsync(sp => Logistics(sp).ReceiveReturnAsync(afterSaleId, null, default));
        await app.RunAsync(sp => AfterSales(sp).ApproveInspection(afterSaleId, "nguyên tem"));
    }

    private static async Task<(decimal Product, decimal Shipping, decimal Total)> RefundAsync(AppHarness app, int afterSaleId)
    {
        var rows = await app.RunAsync(sp => sp.GetRequiredService<IPaymentRefundService>().GetAsync(null, 50, afterSaleId: afterSaleId));
        return (rows.Sum(x => x.ProductAmount), rows.Sum(x => x.ShippingAmount), rows.Sum(x => x.Amount));
    }

    private static async Task<decimal> PaidProductAsync(AppHarness app, int orderId)
    {
        await using var db = app.CreateDbContext();
        var item = await db.OrderItems.AsNoTracking().SingleAsync(x => x.OrderID == orderId && x.ProductVariantID == 1);
        return OrderItemPricing.ShareForUnits(OrderItemPricing.PaidProductAmount(item), item.Quantity, 0, 1, "VND");
    }

    [Theory]
    [InlineData(ReturnReason.ChangeOfMind)]
    [InlineData(ReturnReason.NotAsPictured)]
    public async Task Carrier_return_deducts_the_return_label_from_the_product_refund_and_restocks(ReturnReason reason)
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var stockBefore = await AfterSaleLogisticsWorkflowTests.StockAsync(app, 1, 1);

        var request = await RequestAsync(app, orderId, reason);
        await ApproveAsync(app, request.AfterSaleId);
        var prepared = await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(request.AfterSaleId, default));
        Assert.True(prepared.CustomerPaysReturnShipping);
        var quote = Assert.IsType<decimal>(prepared.ReturnShippingQuote);
        Assert.Equal(5m * TestFixtures.TestUsdToVndRate, quote);   // rate rẻ nhất 5 USD

        var tracking = await AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, Assert.Single(prepared.Shipments));
        Assert.True(await AfterSaleLogisticsWorkflowTests.TrackAsync(app, tracking, ShipmentStatus.Delivered));
        await InspectPassAsync(app, request.AfterSaleId);

        // Hoàn = tiền hàng − phí nhãn trả (5 USD); không hoàn phí ship lượt giao; nhập lại kho
        var refund = await RefundAsync(app, request.AfterSaleId);
        Assert.Equal(await PaidProductAsync(app, orderId) - 5m * TestFixtures.TestUsdToVndRate, refund.Product);
        Assert.Equal((0m, refund.Product), (refund.Shipping, refund.Total));
        var rows = await app.RunAsync(sp => sp.GetRequiredService<IPaymentRefundService>().GetAsync(null, 50, afterSaleId: request.AfterSaleId));
        Assert.Contains("Trừ phí gửi trả", rows[0].Note);
        Assert.Equal(stockBefore.OnHand + 1, (await AfterSaleLogisticsWorkflowTests.StockAsync(app, 1, 1)).OnHand);
    }

    // Live P4 (2026-11-01, đơn 8113): trả HẾT số lượng của dòng vì lý do phía khách từng 400 ở kiểm định — ghi nhận trả
    // (ReturnedQuantity += qty) chạy trước nghĩa vụ hoàn, mà tiền hoàn tính đơn vị đã hoàn theo ReturnedQuantity
    [Fact]
    public async Task Returning_the_whole_line_for_a_customer_reason_refunds_all_units_minus_the_label()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var stockBefore = await AfterSaleLogisticsWorkflowTests.StockAsync(app, 1, 1);

        var request = await RequestAsync(app, orderId, ReturnReason.ChangeOfMind, quantity: 2);   // dòng mua 2, trả 2
        await ApproveAsync(app, request.AfterSaleId);
        var prepared = await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(request.AfterSaleId, default));
        var tracking = await AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, Assert.Single(prepared.Shipments));
        Assert.True(await AfterSaleLogisticsWorkflowTests.TrackAsync(app, tracking, ShipmentStatus.Delivered));
        await InspectPassAsync(app, request.AfterSaleId);

        await using var db = app.CreateDbContext();
        var item = await db.OrderItems.AsNoTracking().SingleAsync(x => x.OrderID == orderId && x.ProductVariantID == 1);
        Assert.Equal(2, item.ReturnedQuantity);
        var refund = await RefundAsync(app, request.AfterSaleId);
        Assert.Equal(OrderItemPricing.PaidProductAmount(item) - 5m * TestFixtures.TestUsdToVndRate, refund.Product);
        Assert.Equal((0m, refund.Product), (refund.Shipping, refund.Total));
        Assert.Equal(stockBefore.OnHand + 2, (await AfterSaleLogisticsWorkflowTests.StockAsync(app, 1, 1)).OnHand);

        // Live 2026-11-07 (#3015): Admin ghi bù nghĩa vụ sau kiểm định từng 400 "vượt số lượng đã mua" (đếm lần trả này hai lần);
        // giờ idempotent: không lỗi, không thêm khoản
        await app.ActAsAdminOperatorAsync(1);
        await app.RunAsync(sp => AfterSales(sp).RefundToUser(request.AfterSaleId));
        await app.RunAsync(sp => AfterSales(sp).RefundToUser(request.AfterSaleId));
        Assert.Equal(refund, await RefundAsync(app, request.AfterSaleId));
    }

    // (giá nhãn, khách đã trả riêng, tiền hàng) → điều chỉnh: dương = trừ, âm = hoàn lại phần trả dư; shop không bù
    [Theory]
    [InlineData(30, 0, 100, 30)]      // trừ đúng phí nhãn
    [InlineData(150, 0, 100, 100)]    // phí > tiền hàng: trừ hết tiền hàng (phần còn lại khách phải trả trước)
    [InlineData(150, 50, 100, 100)]   // đã trả trước 50: trừ 100
    [InlineData(120, 50, 100, 70)]    // nhãn rẻ hơn giá báo: trừ ít hơn
    [InlineData(30, 50, 100, -20)]    // nhãn rẻ hơn cả khoản trả trước: hoàn lại 20
    [InlineData(0, 50, 100, -50)]     // không mua nhãn sau khi đã trả: hoàn đủ khoản trả trước
    public void Deduction_charges_exactly_the_label_cost(int label, int paid, int product, int expected) =>
        Assert.Equal(expected, CustomerPaidReturnRules.Deduction(label, paid, product));

    [Fact]
    public async Task Window_switch_and_product_flag_are_enforced()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;

        await using (var db = app.CreateDbContext())
        {
            (await db.Set<ef.Product>().SingleAsync(x => x.ProductVariants.Any(v => v.Id == 1))).ChangeOfMindReturnable = false;
            await db.SaveChangesAsync();
        }
        Assert.Contains("không nhận trả vì đổi ý", (await Assert.ThrowsAsync<BadRequestException>(() => RequestAsync(app, orderId, ReturnReason.ChangeOfMind))).Message);
        // Hàng lỗi vẫn trả được với sản phẩm bị tắt cờ
        Assert.False((await RequestAsync(app, orderId, ReturnReason.SpoiledProduct)).AfterSaleId == 0);

        var (app2, order2) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var __ = app2;
        await using (var db = app2.CreateDbContext())
        {
            (await db.OrderItems.SingleAsync(x => x.OrderID == order2 && x.ProductVariantID == 1)).DeliveredAt = DateTime.UtcNow.AddDays(-8);
            await db.SaveChangesAsync();
        }
        Assert.Contains("Đã quá 7 ngày", (await Assert.ThrowsAsync<BadRequestException>(() => RequestAsync(app2, order2, ReturnReason.NotAsPictured))).Message);
        await using (var db = app2.CreateDbContext())
        {
            db.Set<BusinessSetting>().Add(new() { Key = BusinessSettingKeys.AfterSalesChangeOfMindWindowDays, Value = "0", UpdatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        Assert.Contains("chưa nhận trả", (await Assert.ThrowsAsync<BadRequestException>(() => RequestAsync(app2, order2, ReturnReason.ChangeOfMind))).Message);
    }

    // labelDiscountUsd: hãng tính nhãn thấp hơn giá báo → phần khách trả dư được hoàn lại (vào phần phí ship)
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Shipping_above_the_refund_needs_the_customer_to_pay_the_difference_before_the_label(int labelDiscountUsd)
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var product = await PaidProductAsync(app, orderId);
        // Phí gửi trả (USD) vượt tiền hàng
        var usd = Math.Ceiling(product / TestFixtures.TestUsdToVndRate) + 2m;
        app.Carrier.RateTemplates = [("TestGround", "TestCarrier", usd, 5)];
        app.Carrier.LabelRate = usd - labelDiscountUsd;

        // Không đồng ý trả phần chênh → gợi ý cửa hàng / tự gửi / trả trước
        var refused = await Assert.ThrowsAsync<BadRequestException>(() => RequestAsync(app, orderId, ReturnReason.ChangeOfMind));
        Assert.Contains("cửa hàng", refused.Message);

        var request = await RequestAsync(app, orderId, ReturnReason.ChangeOfMind, payDifference: true);
        await ApproveAsync(app, request.AfterSaleId);
        var prepared = await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(request.AfterSaleId, default));

        // Mua nhãn bị chặn, tạo khoản khách trả phần chênh; chưa trả → vẫn chặn
        await Assert.ThrowsAsync<ConflictException>(() => AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, Assert.Single(prepared.Shipments)));
        var logistics = await app.RunAsync(sp => Logistics(sp).GetAsync(request.AfterSaleId, default));
        var payment = Assert.Single(logistics.Payments, x => x.Purpose == PaymentPurpose.AfterSaleReturnShippingDifference);
        Assert.Equal(usd * TestFixtures.TestUsdToVndRate - product, payment.Amount);
        Assert.Equal(payment.Amount, logistics.ReturnShippingDifferenceAmount);
        await Assert.ThrowsAsync<ConflictException>(() => AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, Assert.Single(prepared.Shipments)));

        // Khách đã trả (IPN) → mua được; khách chịu đúng giá nhãn thật: hoàn = tiền hàng + đã trả trước − giá nhãn (shop không bù)
        await using (var db = app.CreateDbContext())
        {
            var row = await db.Set<es.Payment>().SingleAsync(x => x.Id == payment.PaymentId);
            (row.PaymentStatus, row.PaidAt) = (PaymentStatus.Paid, DateTime.UtcNow);
            await db.SaveChangesAsync();
        }
        var tracking = await AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, Assert.Single(prepared.Shipments));
        Assert.True(await AfterSaleLogisticsWorkflowTests.TrackAsync(app, tracking, ShipmentStatus.Delivered));
        await InspectPassAsync(app, request.AfterSaleId);
        var refund = await RefundAsync(app, request.AfterSaleId);
        // Nhãn rẻ hơn giá báo → trừ ít hơn vào tiền hàng (chỉ khi nhãn rẻ hơn cả khoản trả trước mới hoàn vào phần phí ship)
        Assert.Equal((labelDiscountUsd * TestFixtures.TestUsdToVndRate, 0m, labelDiscountUsd * TestFixtures.TestUsdToVndRate),
            (refund.Product, refund.Shipping, refund.Total));
    }

    // AS1 (user 2026-11-01): the customer prepaid the difference, then never sent the goods → Admin closes as not returned.
    // Label never bought (or voided) → full refund obligation of the prepayment; label still valid at the carrier → kept, reason noted.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Closing_unreturned_request_refunds_an_unused_shipping_prepayment(bool labelBought)
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var product = await PaidProductAsync(app, orderId);
        var usd = Math.Ceiling(product / TestFixtures.TestUsdToVndRate) + 2m;
        app.Carrier.RateTemplates = [("TestGround", "TestCarrier", usd, 5)];
        app.Carrier.LabelRate = usd;
        var request = await RequestAsync(app, orderId, ReturnReason.ChangeOfMind, payDifference: true);
        await ApproveAsync(app, request.AfterSaleId);
        var prepared = await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(request.AfterSaleId, default));
        await Assert.ThrowsAsync<ConflictException>(() => AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, Assert.Single(prepared.Shipments)));
        var payment = Assert.Single((await app.RunAsync(sp => Logistics(sp).GetAsync(request.AfterSaleId, default))).Payments,
            x => x.Purpose == PaymentPurpose.AfterSaleReturnShippingDifference);
        await using (var db = app.CreateDbContext())
        {
            var row = await db.Set<es.Payment>().SingleAsync(x => x.Id == payment.PaymentId);
            (row.PaymentStatus, row.PaidAt) = (PaymentStatus.Paid, DateTime.UtcNow);
            await db.SaveChangesAsync();
        }
        if (labelBought)
            await AfterSaleLogisticsWorkflowTests.BuyLabelAsync(app, Assert.Single(prepared.Shipments));
        await using (var db = app.CreateDbContext())
        {
            (await db.Set<AfterSales>().SingleAsync(x => x.Id == request.AfterSaleId)).ReturnHandoverDeadline = DateTime.UtcNow.AddDays(-1);
            await db.SaveChangesAsync();
        }

        await app.ActAsAdminOperatorAsync(AdminId);
        var closed = await app.RunAsync(sp => AfterSales(sp).CloseNotReturnedAsync(request.AfterSaleId, "Khách không gửi", default));
        Assert.Equal(AfterSaleRequestStatus.ClosedNotReturned, closed.AfterSaleRequestStatus);
        var rows = await app.RunAsync(sp => sp.GetRequiredService<IPaymentRefundService>().GetAsync(null, 50, afterSaleId: request.AfterSaleId));
        await using var check = app.CreateDbContext();
        var note = (await check.Set<AfterSales>().AsNoTracking().SingleAsync(x => x.Id == request.AfterSaleId)).ResolutionNote;
        if (labelBought)
        {
            Assert.Empty(rows);
            Assert.Contains(ReturnShippingPrepaymentRules.KeptNote, note);
        }
        else
        {
            var refund = Assert.Single(rows);
            Assert.Equal((payment.Amount, payment.Amount, PaymentRefundStatus.Pending, PaymentRefundReason.AfterSalePrepaymentUnused),
                (refund.Amount, refund.ShippingAmount, refund.Status, refund.Reason));
            Assert.Contains(ReturnShippingPrepaymentRules.RefundNote, note);
        }
    }

    [Fact]
    public async Task Self_ship_gets_a_receiving_warehouse_on_approval_and_no_deduction()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var request = await RequestAsync(app, orderId, ReturnReason.ChangeOfMind, ReturnMethod.SelfShip);
        Assert.Null((await app.RunAsync(sp => Logistics(sp).GetAsync(request.AfterSaleId, default))).ReturnShippingQuote);   // không báo phí: không dùng hãng của shop

        // Chưa duyệt: không khai được; duyệt → có kho nhận
        app.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).SubmitSelfShipAsync(request.AfterSaleId,
            new SelfShipSubmitDto { Carrier = "Viettel Post", TrackingCode = "VTP123" }, default)));
        await ApproveAsync(app, request.AfterSaleId);
        Assert.NotNull((await app.RunAsync(sp => Logistics(sp).GetAsync(request.AfterSaleId, default))).ReceivingWarehouseId);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(request.AfterSaleId, default)));

        // Khách khác không khai được; chủ yêu cầu khai → đã bàn giao
        app.ActAs(2, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Logistics(sp).SubmitSelfShipAsync(request.AfterSaleId,
            new SelfShipSubmitDto { Carrier = "Viettel Post", TrackingCode = "VTP123" }, default)));
        app.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).SubmitSelfShipAsync(request.AfterSaleId,
            new SelfShipSubmitDto { Carrier = " ", TrackingCode = "VTP123" }, default)));
        var shipped = await app.RunAsync(sp => Logistics(sp).SubmitSelfShipAsync(request.AfterSaleId,
            new SelfShipSubmitDto { Carrier = "Viettel Post", TrackingCode = "VTP123" }, default));
        Assert.Equal(("Viettel Post", "VTP123"), (shipped.SelfShipCarrier, shipped.SelfShipTrackingCode));
        Assert.NotNull(shipped.ReturnHandedOverAt);

        await InspectPassAsync(app, request.AfterSaleId);
        var refund = await RefundAsync(app, request.AfterSaleId);
        Assert.Equal((await PaidProductAsync(app, orderId), 0m), (refund.Product, refund.Shipping));
    }
}
