using Ecommerce.Application.Interfaces.Services;
using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Hủy nhãn của đơn hàng ở màn đóng gói (2026-11-09; live: Lalamove sandbox không có tài xế nhận → kho cần hủy và đặt lại).
// Hãng chưa lấy hàng → hủy ở hãng, kiện về "đã đóng gói", mua lại được; hãng từ chối / đã lấy hàng / chưa có nhãn → không đổi gì.
public class PackingVoidLabelTests
{
    private const int AdminId = 1;
    private const int WarehouseId = 1;

    private static IPackingService Packing(IServiceProvider sp) => sp.GetRequiredService<IPackingService>();

    private static async Task<(OrderWarehouseShipment Shipment, List<Parcel> Parcels, es.Order Order)> StateAsync(AppHarness app, int orderId)
    {
        await using var db = app.CreateDbContext();
        var shipment = await db.Set<OrderWarehouseShipment>().AsNoTracking().Include(x => x.Parcels)
            .SingleAsync(x => x.OrderWarehouse.OrderId == orderId && x.AftersaleId == null);
        return (shipment, shipment.Parcels.ToList(), await db.Orders.AsNoTracking().SingleAsync(x => x.Id == orderId));
    }

    [Fact]
    public async Task Voiding_before_pickup_cancels_at_the_carrier_and_the_shipment_can_be_relabelled()
    {
        var (app, orderId, oldCode) = await OrderLifecycleWorkflowTests.LabelledOrderAsync();
        await using var _ = app;
        var labelled = await StateAsync(app, orderId);

        await app.ActAsAdminOperatorAsync(AdminId);
        await app.RunAsync(sp => Packing(sp).VoidLabelAsync(labelled.Shipment.Id, default));

        Assert.Single(app.Carrier.VoidRequests);
        Assert.Contains(app.Carrier.Voided, x => x.Length > 0);
        var voided = await StateAsync(app, orderId);
        Assert.Equal((LabelPurchaseStatus.Voided, OrderWarehouseShipmentStatus.PackingConfirmed, (string?)null, (decimal?)null),
            (voided.Shipment.LabelPurchaseStatus, voided.Shipment.Status, voided.Shipment.TrackingCode, voided.Shipment.ActualShippingRate));
        Assert.All(voided.Parcels, x => Assert.Equal(ParcelStatus.PackingConfirmed, x.Status));
        Assert.NotEqual(labelled.Order.OrderFulfillmentStatus, voided.Order.OrderFulfillmentStatus);

        // Mã cũ không còn thuộc kiện nào: tracking / webhook hủy của hãng sau đó không đổi gì
        Assert.False(await app.RunAsync(sp => sp.GetRequiredService<IShipmentTrackingService>().ApplyCarrierTrackingUpdateAsync(
            new CarrierTrackingUpdate { TrackingCode = oldCode, Status = ShipmentStatus.Cancelled, OccurredAt = DateTime.UtcNow }, default)));

        // Báo giá + mua lại như bình thường: nhãn mới, trạng thái đơn quay lại như lúc có nhãn
        var rates = await app.RunAsync(sp => Packing(sp).GetRatesAsync(labelled.Shipment.Id, default));
        await app.RunAsync(sp => Packing(sp).BuyLabelAsync(labelled.Shipment.Id, rates.AvailableRates!.Rates.OrderBy(x => x.Rate).First().RateId, default));
        var relabelled = await StateAsync(app, orderId);
        Assert.Equal(LabelPurchaseStatus.Purchased, relabelled.Shipment.LabelPurchaseStatus);
        Assert.NotNull(relabelled.Shipment.TrackingCode);
        Assert.NotEqual(oldCode, relabelled.Shipment.TrackingCode);
        Assert.Equal(labelled.Order.OrderFulfillmentStatus, relabelled.Order.OrderFulfillmentStatus);
    }

    [Fact]
    public async Task Carrier_refusal_pickup_or_no_label_leaves_everything_unchanged()
    {
        var (app, orderId, code) = await OrderLifecycleWorkflowTests.LabelledOrderAsync();
        await using var _ = app;
        var shipmentId = (await StateAsync(app, orderId)).Shipment.Id;
        await app.ActAsAdminOperatorAsync(AdminId);

        // Hãng từ chối hủy (đã có tài xế nhận...) → 400, nhãn giữ nguyên
        app.Carrier.RefuseVoid = true;
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Packing(sp).VoidLabelAsync(shipmentId, default)));
        Assert.Equal((LabelPurchaseStatus.Purchased, code), ((await StateAsync(app, orderId)).Shipment.LabelPurchaseStatus, (await StateAsync(app, orderId)).Shipment.TrackingCode));
        app.Carrier.RefuseVoid = false;

        // Hãng đã lấy hàng → 400 trước khi gọi hãng
        Assert.True(await app.RunAsync(sp => sp.GetRequiredService<IShipmentTrackingService>().ApplyCarrierTrackingUpdateAsync(
            new CarrierTrackingUpdate { TrackingCode = code, Status = ShipmentStatus.InTransit, OccurredAt = DateTime.UtcNow }, default)));
        var calls = app.Carrier.VoidRequests.Count;
        await app.ActAsAdminOperatorAsync(AdminId);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Packing(sp).VoidLabelAsync(shipmentId, default)));
        Assert.Equal(calls, app.Carrier.VoidRequests.Count);
    }

    [Fact]
    public async Task A_shipment_without_a_label_cannot_be_voided_and_staff_of_another_warehouse_cannot_void()
    {
        var (app, orderId, _) = await OrderLifecycleWorkflowTests.LabelledOrderAsync();
        await using var __ = app;
        var shipmentId = (await StateAsync(app, orderId)).Shipment.Id;

        // Nhân viên kho khác: không thao tác được kho này
        app.ActAs(2, "Warehouse");
        await Assert.ThrowsAnyAsync<Exception>(() => app.RunAsync(sp => Packing(sp).VoidLabelAsync(shipmentId, default)));
        Assert.Equal(LabelPurchaseStatus.Purchased, (await StateAsync(app, orderId)).Shipment.LabelPurchaseStatus);

        await app.ActAsAdminOperatorAsync(AdminId);
        await app.RunAsync(sp => Packing(sp).VoidLabelAsync(shipmentId, default));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Packing(sp).VoidLabelAsync(shipmentId, default)));   // đã hủy
        Assert.Single(app.Carrier.VoidRequests);
    }
}
