using Ecommerce.Application.Interfaces.Services;
using backend.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Màn đóng gói và hành trình của đơn chỉ gồm kiện giao của đơn. Kiện đổi / trả (AftersaleId) không có giá / tiền tệ lúc checkout;
// trước đây vẫn nằm trong chi tiết đóng gói → màn hình hiện "kiện giao" rỗng và sập vì mã tiền tệ trống.
public class PackingDetailExcludesAfterSaleShipmentsTests
{
    [Fact]
    public async Task Return_shipment_is_not_listed_as_an_order_shipment()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        await app.ActAsAdminOperatorAsync(1);
        var before = await app.RunAsync(sp => sp.GetRequiredService<IPackingService>().GetPackingDetailAsync(orderId, 1, default));

        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId);
        await app.ActAsAdminOperatorAsync(1);
        var prepared = await app.RunAsync(sp => sp.GetRequiredService<IAfterSaleLogisticsService>().PrepareReturnShipmentAsync(afterSaleId, default));
        var returnShipmentId = Assert.Single(prepared.Shipments).ShipmentId;

        var detail = await app.RunAsync(sp => sp.GetRequiredService<IPackingService>().GetPackingDetailAsync(orderId, 1, default));
        var list = await app.RunAsync(sp => sp.GetRequiredService<IPackingService>().GetShipmentsAsync(orderId, 1, default));

        Assert.DoesNotContain(detail.Shipments, x => x.Id == returnShipmentId);
        Assert.Equal(before.Shipments.Select(x => x.Id), detail.Shipments.Select(x => x.Id));
        Assert.Equal(before.ShipmentCount, detail.ShipmentCount);
        Assert.Equal(before.ParcelCount, detail.ParcelCount);
        Assert.DoesNotContain(list, x => x.ShipmentId == returnShipmentId);
        Assert.All(list, x => Assert.False(string.IsNullOrEmpty(x.CheckoutCurrency)));
    }

    [Fact]
    public async Task Order_timeline_does_not_show_the_return_shipment_tracking()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId);
        await app.ActAsAdminOperatorAsync(1);
        var prepared = await app.RunAsync(sp => sp.GetRequiredService<IAfterSaleLogisticsService>().PrepareReturnShipmentAsync(afterSaleId, default));
        var returnShipmentId = Assert.Single(prepared.Shipments).ShipmentId;
        await using (var db = app.CreateDbContext())
        {
            db.Add(new ShipmentTrackingEvent
            {
                OrderWarehouseShipmentId = returnShipmentId,
                status = ShipmentStatus.Delivered,
                Description = "RETURN-LEG",
                OccuredAt = DateTime.UtcNow,
                TrackingCode = "RET1"
            });
            await db.SaveChangesAsync();
        }

        app.ActAs(1, "Admin");
        var events = await app.RunAsync(sp => sp.GetRequiredService<IShipmentTrackingService>().GetOrderTrackingEventsAsync(orderId));
        Assert.DoesNotContain(events, x => x.OrderWarehouseShipmentId == returnShipmentId);
    }
}
