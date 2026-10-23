using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Đơn VNPay đã giao → trả hàng một phần nhiều lần → kiểm định đạt → nghĩa vụ hoàn theo giá thực trả
// (policy 6) → approve/complete → payment PartiallyRefunded. DI thật trên SQLite, carrier giả.
public class AfterSaleRefundWorkflowTests
{
    private const int CustomerId = 3;
    private const int AdminId = 1;
    private const int WarehouseId = 1;

    // beforeCheckout: chuẩn bị thêm trước khi khách checkout giỏ (vd chọn add-on, s15r); hook phải trả lại vai khách
    internal static async Task<(AppHarness App, int OrderId)> DeliveredVnPayOrderAsync(IDictionary<string, string?>? configuration = null,
        Func<AppHarness, Task>? beforeCheckout = null)
    {
        var app = new AppHarness(configuration);
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);

        app.ActAs(CustomerId, "Customer");
        if (beforeCheckout != null)
        {
            await beforeCheckout(app);
            app.ActAs(CustomerId, "Customer");
        }
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        var checkout = await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutMyCartAsync());
        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));

        var query = new Uri(placed.PaymentUrl!).Query.TrimStart('?').Split('&')
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));
        var ipn = new Dictionary<string, string>
        {
            ["vnp_TmnCode"] = query["vnp_TmnCode"],
            ["vnp_TxnRef"] = query["vnp_TxnRef"],
            ["vnp_Amount"] = query["vnp_Amount"],
            ["vnp_ResponseCode"] = "00",
            ["vnp_TransactionStatus"] = "00",
            ["vnp_TransactionNo"] = "90001"
        };
        var signed = ipn.Append(new(VnPaySignature.SecureHashKey,
            VnPaySignature.Sign(VnPaySignature.BuildQuery(ipn), AppHarness.VnPayTestSecret))).ToList();
        Assert.Equal("00", await app.RunAsync(async sp => (await sp.GetRequiredService<IVnPayService>().HandleIpnAsync(signed)).RspCode));

        await app.ActAsAdminOperatorAsync(AdminId);
        await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().ConfirmOrderAsync(placed.OrderId));

        var packing = (IServiceProvider sp) => sp.GetRequiredService<IPackingService>();
        var shipmentId = (await app.RunAsync(sp => packing(sp).GetShipmentsAsync(placed.OrderId, WarehouseId, default))).Single().ShipmentId;
        await app.RunAsync(sp => packing(sp).ConfirmPackingShipmentAsync(shipmentId, default));
        var rates = await app.RunAsync(sp => packing(sp).GetRatesAsync(shipmentId, default));
        await app.RunAsync(sp => packing(sp).BuyLabelAsync(shipmentId, rates.AvailableRates!.Rates.OrderBy(x => x.Rate).First().RateId, default));

        string trackingCode;
        await using (var db = app.CreateDbContext())
            trackingCode = (await db.Set<OrderWarehouseShipmentParcelProvider>().SingleAsync()).TrackingNumber!;

        Assert.True(await app.RunAsync(sp => sp.GetRequiredService<IShipmentTrackingService>().ApplyCarrierTrackingUpdateAsync(
            new CarrierTrackingUpdate { TrackingCode = trackingCode, Status = ShipmentStatus.Delivered, OccurredAt = DateTime.UtcNow }, default)));

        return (app, placed.OrderId);
    }

    [Fact]
    public async Task Partial_returns_refund_the_paid_price_by_unit_and_never_more_than_paid()
    {
        var (app, orderId) = await DeliveredVnPayOrderAsync();
        await using var _ = app;

        es.OrderItem line;
        await using (var db = app.CreateDbContext())
            line = await db.OrderItems.AsNoTracking().SingleAsync(x => x.OrderID == orderId && x.ProductVariantID == 1);
        Assert.Equal(2, line.Quantity);

        var paidProduct = OrderItemPricing.PaidProductAmount(line);
        var paidShipping = OrderItemPricing.PaidShippingAmount(line);
        Assert.True(paidShipping > 0);

        var afterSales = (IServiceProvider sp) => sp.GetRequiredService<IAfterSalesService>();
        var refunds = (IServiceProvider sp) => sp.GetRequiredService<IPaymentRefundService>();

        async Task<int> ReturnOneUnitAsync()
        {
            app.ActAs(CustomerId, "Customer");
            var request = await app.RunAsync(sp => afterSales(sp).CreateReturnRequestAsync(new ReturnRequestModel
            {
                OrderId = orderId,
                OrderItemId = line.Id,
                ProductVariantId = 1,
                Quantity = 1,
                Reason = ReturnReason.SpoiledProduct,
                PickUpAddressId = 1,
                ImageFiles = []
            }, default));

            await app.ActAsAdminOperatorAsync(AdminId);
            var approved = await app.RunAsync(sp => afterSales(sp).ApproveAfterSalesRequestAsync(request.AfterSaleId, default));

            await using (var db = app.CreateDbContext())
            {
                var entity = await db.Set<AfterSales>().AsNoTracking().SingleAsync(x => x.Id == request.AfterSaleId);
                Assert.NotNull(entity.RequestDeadlineSnapshot);
                Assert.Equal(6, entity.ReturnHandoverDaysSnapshot);
                Assert.Equal(entity.ApprovedAt!.Value.AddDays(6), entity.ReturnHandoverDeadline);
            }

            // Kiểm định chỉ sau khi kho nhận hàng trả (vận đơn trả hàng → nhận hàng)
            await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => afterSales(sp).ApproveInspection(request.AfterSaleId, "chưa nhận")));
            await app.RunAsync(sp => sp.GetRequiredService<IAfterSaleLogisticsService>().PrepareReturnShipmentAsync(request.AfterSaleId, default));
            await app.RunAsync(sp => sp.GetRequiredService<IAfterSaleLogisticsService>().ReceiveReturnAsync(request.AfterSaleId, "đã nhận", default));
            await app.RunAsync(sp => afterSales(sp).ApproveInspection(request.AfterSaleId, "đạt"));
            // Kiểm định lặp lại không tạo nghĩa vụ thứ 2
            await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => afterSales(sp).ApproveInspection(request.AfterSaleId, "lặp")));
            await app.RunAsync(sp => afterSales(sp).RefundToUser(request.AfterSaleId));
            return request.AfterSaleId;
        }

        var first = await ReturnOneUnitAsync();
        var second = await ReturnOneUnitAsync();

        await app.ActAsAdminOperatorAsync(AdminId);
        var all = await app.RunAsync(sp => refunds(sp).GetAsync(null, 50));
        Assert.Equal(2, all.Count);
        Assert.All(all, x => Assert.Equal(PaymentRefundReason.AfterSaleReturn, x.Reason));

        var r1 = all.Single(x => x.AfterSaleId == first);
        var r2 = all.Single(x => x.AfterSaleId == second);

        // Hoàn theo giá thực trả (không phải giá niêm yết), lũy kế theo đơn vị: tổng 2 lần = đúng phần đã trả
        Assert.Equal(paidProduct, r1.ProductAmount + r2.ProductAmount);
        Assert.Equal(paidShipping, r1.ShippingAmount + r2.ShippingAmount);
        Assert.Equal(OrderItemPricing.ShareForUnits(paidProduct, 2, 0, 1, "VND"), r1.ProductAmount);
        Assert.All(all, x => Assert.Equal(x.Amount, x.ProductAmount + x.ShippingAmount));

        await using (var db = app.CreateDbContext())
        {
            var item = await db.OrderItems.AsNoTracking().SingleAsync(x => x.Id == line.Id);
            Assert.Equal(2, item.ReturnedQuantity);
            Assert.Equal(OrderItemReceiptStatus.Returned, item.ReceiptStatus);
        }

        // Duyệt + xác nhận đã hoàn lần 1: payment hoàn một phần
        await app.RunAsync(sp => refunds(sp).ApproveAsync(r1.Id, null));
        await app.RunAsync(sp => refunds(sp).CompleteAsync(r1.Id, new CompletePaymentRefundDto { ProviderReference = "VNP-RF-1" }));

        await using (var db = app.CreateDbContext())
        {
            Assert.Equal(PaymentStatus.PartiallyRefunded, (await db.Payments.AsNoTracking().SingleAsync(x => x.OrderId == orderId)).PaymentStatus);
            Assert.Equal(PaymentStatus.PartiallyRefunded, (await db.Orders.AsNoTracking().SingleAsync(x => x.Id == orderId)).PaymentStatus);
            Assert.Equal(4, await db.Set<PaymentRefundEvent>().CountAsync()); // 2 created + approved + completed
        }
    }
}
