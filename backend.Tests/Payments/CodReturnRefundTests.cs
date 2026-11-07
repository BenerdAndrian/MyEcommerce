using backend.Tests.Infrastructure;
using backend.Tests.Workflows;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Payments;

// COD trả hàng trước khi hãng chuyển tiền về (design/cod.md §6, lỗi tìm thấy khi chạy thật 2026-11-07 trên đơn GHN staging #12114):
// khách đã trả tiền mặt cho hãng → kiểm định đạt phải ghi nghĩa vụ hoàn (cần tài khoản nhận), tối đa phần hãng đã thu;
// hoàn xong rồi tiền thu hộ mới về thì vẫn ghi nhận tiền về, giữ trạng thái "đã hoàn một phần".
public class CodReturnRefundTests
{
    private const int CustomerId = 3;

    private static IPaymentRefundService Refunds(IServiceProvider sp) => sp.GetRequiredService<IPaymentRefundService>();

    [Fact]
    public void Refund_base_counts_cod_money_the_carrier_already_collected()
    {
        Assert.Equal(500m, RefundablePaymentRules.Base(PaymentStatus.Paid, 500m, 0m));
        Assert.Equal(500m, RefundablePaymentRules.Base(PaymentStatus.PartiallyRefunded, 500m, 0m));
        // COD chưa chuyển về: tối đa phần hãng đã thu; chưa giao (chưa thu) / online chưa trả → không hoàn
        Assert.Equal(300m, RefundablePaymentRules.Base(PaymentStatus.Pending, 500m, 300m));
        Assert.Equal(500m, RefundablePaymentRules.Base(PaymentStatus.Pending, 500m, 900m));
        Assert.Null(RefundablePaymentRules.Base(PaymentStatus.Pending, 500m, 0m));
        Assert.Null(RefundablePaymentRules.Base(PaymentStatus.Refunded, 500m, 500m));
        Assert.Null(RefundablePaymentRules.Base(PaymentStatus.Failed, 500m, 500m));
    }

    [Fact]
    public async Task Return_on_a_delivered_cod_order_is_refunded_before_and_still_recorded_after_the_carrier_transfers()
    {
        var (app, _, orderId, total, parcels) = await CodReconcileTests.DeliveredCodOrderAsync();
        await using var _d = app;

        // Hãng đã thu cả đơn khi giao, chưa chuyển về: payment vẫn Pending
        Assert.Equal(total, await app.RunAsync(sp => sp.GetRequiredService<ICodCollections>().CollectedByCarrierAsync(orderId)));
        await using (var db = app.CreateDbContext())
            Assert.Equal(PaymentStatus.Pending, (await db.Set<es.Payment>().AsNoTracking().SingleAsync(x => x.OrderId == orderId)).PaymentStatus);

        var returnId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId);
        await AfterSaleLogisticsWorkflowTests.ShipReturnToWarehouseAsync(app, returnId);
        await app.RunAsync(sp => sp.GetRequiredService<IAfterSalesService>().ApproveInspection(returnId, "đạt"));

        // Nghĩa vụ hoàn có ngay, khách cần nhập tài khoản nhận (COD không có cổng để hoàn về)
        app.ActAs(CustomerId, "Customer");
        var mine = Assert.Single(await app.RunAsync(sp => Refunds(sp).GetForMyOrderAsync(orderId)));
        Assert.True(mine.NeedsBankAccount);
        await using (var db = app.CreateDbContext())
        {
            var refund = await db.Set<PaymentRefund>().AsNoTracking().SingleAsync(x => x.AfterSaleId == returnId);
            Assert.True(refund.Amount > 0m && refund.Amount <= total);
            Assert.Equal(PaymentRefundReason.AfterSaleReturn, refund.Reason);
        }

        // Shop chuyển khoản hoàn cho khách trước khi hãng trả tiền → payment "đã hoàn một phần"
        app.ActAs(1, "Admin");
        int refundId;
        await using (var db = app.CreateDbContext())
            refundId = (await db.Set<PaymentRefund>().AsNoTracking().SingleAsync(x => x.AfterSaleId == returnId)).Id;
        await app.RunAsync(sp => Refunds(sp).ApproveAsync(refundId, "ok"));
        await app.RunAsync(sp => Refunds(sp).CompleteAsync(refundId, new CompletePaymentRefundDto { ProviderReference = "CK-HOAN-1" }));

        // Tiền thu hộ về sau đó: vẫn ghi giao dịch + ngày nhận, không đè trạng thái hoàn, không ghi lại lần hai
        await app.RunAsync(sp => sp.GetRequiredService<ICodReconcileService>().ConfirmManuallyAsync(parcels.Single(),
            new CodManualConfirmRequest { Amount = total, Reference = "GHN-PHIEN-9", Reason = "Đối soát phiên chuyển tiền của hãng" }, default));
        await using (var db = app.CreateDbContext())
        {
            var payment = await db.Set<es.Payment>().AsNoTracking().SingleAsync(x => x.OrderId == orderId);
            var order = await db.Set<es.Order>().AsNoTracking().SingleAsync(x => x.Id == orderId);
            Assert.NotNull(payment.PaidAt);
            Assert.Equal("GHN-PHIEN-9", payment.ProviderTransactionId);
            Assert.Equal(PaymentStatus.PartiallyRefunded, payment.PaymentStatus);
            Assert.Equal(PaymentStatus.PartiallyRefunded, order.PaymentStatus);
            Assert.Equal(1, await db.Set<PaymentTransaction>().CountAsync(x => x.PaymentId == payment.Id && x.ProviderTransactionId == "GHN-PHIEN-9"));
        }
    }

    [Fact]
    public async Task Undelivered_cod_order_has_nothing_collected_to_refund()
    {
        await using var app = await CodWorkflowTests.CodAppAsync();
        var (orderId, _, _) = await CodWorkflowTests.LabelledCodOrderAsync(app);
        Assert.Equal(0m, await app.RunAsync(sp => sp.GetRequiredService<ICodCollections>().CollectedByCarrierAsync(orderId)));
    }
}
