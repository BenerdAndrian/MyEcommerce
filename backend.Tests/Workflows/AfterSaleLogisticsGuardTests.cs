using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Chặn trạng thái của vận chuyển đổi / trả (nhánh lỗi chưa có test, đo độ phủ 2026-11-07): vận đơn trả chỉ cho yêu cầu đã
// duyệt và chưa nhận hàng, nhận hàng chỉ khi đã duyệt, gửi trả / báo phí gửi trả chỉ cho hàng kiểm định không đạt,
// hủy nhãn chỉ khi nhãn đã mua và hãng chưa lấy, tự gửi chỉ cho yêu cầu chọn tự gửi của chính khách. Bị chặn → không mua nhãn.
public class AfterSaleLogisticsGuardTests
{
    private const int CustomerId = 3;
    private const int OtherCustomerId = 2;
    private const int AdminId = 1;

    private static IAfterSaleLogisticsService Logistics(IServiceProvider sp) => sp.GetRequiredService<IAfterSaleLogisticsService>();

    [Fact]
    public async Task A_pending_request_cannot_get_a_return_label_be_received_sent_back_or_self_shipped()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var pendingId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId, approve: false);
        var buysBefore = app.Carrier.BuyRequests.Count;

        await app.ActAsAdminOperatorAsync(AdminId);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(pendingId, default)));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).ReceiveReturnAsync(pendingId, "nhận", default)));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).QuoteSendBackAsync(pendingId, default)));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).CreateSendBackShipmentAsync(pendingId, default)));

        // Tự gửi: yêu cầu này chọn hãng tới lấy → 400; khách khác → 404 (không lộ id)
        var dto = new SelfShipSubmitDto { Carrier = "Viettel Post", TrackingCode = "VTP123456" };
        app.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).SubmitSelfShipAsync(pendingId, dto, default)));
        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Logistics(sp).SubmitSelfShipAsync(pendingId, dto, default)));

        Assert.Equal(buysBefore, app.Carrier.BuyRequests.Count);
        await using var db = app.CreateDbContext();
        Assert.False(await db.Set<OrderWarehouseShipment>().AnyAsync(x => x.AftersaleId == pendingId));
    }

    [Fact]
    public async Task After_the_return_arrives_no_new_return_label_no_void_and_no_send_back_before_a_rejection()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var returnId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId);
        var shipment = await AfterSaleLogisticsWorkflowTests.ShipReturnToWarehouseAsync(app, returnId);

        // Kho đã nhận: không tạo vận đơn trả nữa; hãng đã lấy → không hủy nhãn; vận đơn lạ / của yêu cầu khác → 404
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(returnId, default)));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).VoidShipmentLabelAsync(returnId, shipment.ShipmentId, default)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Logistics(sp).VoidShipmentLabelAsync(returnId, 999_999, default)));
        var otherId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId);
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Logistics(sp).VoidShipmentLabelAsync(otherId, shipment.ShipmentId, default)));

        // Kiểm định chưa có kết quả (chưa không đạt) → chưa báo phí / tạo vận đơn gửi trả
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).QuoteSendBackAsync(returnId, default)));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Logistics(sp).CreateSendBackShipmentAsync(returnId, default)));

        await using var db = app.CreateDbContext();
        var label = await db.Set<OrderWarehouseShipment>().AsNoTracking().SingleAsync(x => x.Id == shipment.ShipmentId);
        Assert.Equal(LabelPurchaseStatus.Purchased, label.LabelPurchaseStatus);   // nhãn không bị hủy
        Assert.Single(await db.Set<OrderWarehouseShipment>().AsNoTracking().Where(x => x.AftersaleId == returnId).ToListAsync());
    }

    [Fact]
    public async Task A_label_that_was_never_bought_cannot_be_voided()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var returnId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId);
        await app.ActAsAdminOperatorAsync(AdminId);
        var prepared = await app.RunAsync(sp => Logistics(sp).PrepareReturnShipmentAsync(returnId, default));
        var voidsBefore = app.Carrier.BuyRequests.Count;

        await Assert.ThrowsAsync<BadRequestException>(() =>
            app.RunAsync(sp => Logistics(sp).VoidShipmentLabelAsync(returnId, Assert.Single(prepared.Shipments).ShipmentId, default)));
        Assert.Equal(voidsBefore, app.Carrier.BuyRequests.Count);
    }
}
