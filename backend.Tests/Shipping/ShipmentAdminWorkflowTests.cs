using backend.Tests.Infrastructure;
using backend.Tests.Workflows;
using Ecommerce.Application.Features.Shipping.Shipments;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Shipping;

// api/Shipment: danh mục hãng / phương thức ship (công tắc toàn cục của Admin), danh sách shipment của đơn,
// lịch sử tracking theo đơn (chủ đơn + Admin). Harness chỉ có adapter giả "EasyPost" (Id 3 trong danh mục).
public class ShipmentAdminWorkflowTests
{
    private const int EasyPostId = 3;
    private const int GhtkId = 2;

    private static IShippingProviderService Providers(IServiceProvider sp) => sp.GetRequiredService<IShippingProviderService>();
    private static IShippingMethodService Methods(IServiceProvider sp) => sp.GetRequiredService<IShippingMethodService>();

    [Fact]
    public async Task Provider_switch_is_persisted_and_a_deactivated_provider_quotes_nowhere()
    {
        await using var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);
        app.ActAs(1, "Admin");

        var all = await app.RunAsync(sp => Providers(sp).GetAllShippingProvidersAsync());
        Assert.Equal(["GHN", "GHTK", "EasyPost", "Lalamove"], all.OrderBy(x => x.ShipmentProviderId).Select(x => x.ShipmentProviderCode));

        Task<List<RouteProvider>> Route() => app.RunAsync(sp =>
            sp.GetRequiredService<IShippingProviderAvailability>().GetProvidersForRouteAsync(1, "VN", "US"));

        Assert.Single(await Route());

        await app.RunAsync(sp => Providers(sp).UpdateShippingProviderDeActiveAsync(EasyPostId));
        Assert.Empty(await Route());
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Providers(sp).UpdateShippingProviderDeActiveAsync(EasyPostId)));

        await app.RunAsync(sp => Providers(sp).UpdateShippingProviderActiveAsync(EasyPostId));
        Assert.Single(await Route());
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Providers(sp).UpdateShippingProviderActiveAsync(EasyPostId)));

        await using var check = app.CreateDbContext();
        Assert.True((await check.Set<ShipmentProvider>().AsNoTracking().SingleAsync(x => x.Id == EasyPostId)).IsActive);
    }

    [Fact]
    public async Task Provider_without_an_adapter_cannot_be_activated_and_unknown_ids_are_404()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");

        // GHTK chỉ là danh mục dự kiến, chưa có adapter
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Providers(sp).UpdateShippingProviderActiveAsync(GhtkId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Providers(sp).UpdateShippingProviderActiveAsync(99)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Providers(sp).UpdateShippingProviderDeActiveAsync(99)));

        await using var db = app.CreateDbContext();
        Assert.False((await db.Set<ShipmentProvider>().AsNoTracking().SingleAsync(x => x.Id == GhtkId)).IsActive);
    }

    [Fact]
    public async Task Shipping_method_switch_is_persisted_and_rejects_repeats_and_unknown_ids()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");

        var methods = await app.RunAsync(sp => Methods(sp).GetAllShippingMethodsAsync());
        Assert.NotEmpty(methods);
        var id = methods.First().ShipmentMethodId;

        await app.RunAsync(sp => Methods(sp).UpdateShippingMethodDeActiveAsync(id));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Methods(sp).UpdateShippingMethodDeActiveAsync(id)));
        Assert.False((await app.RunAsync(sp => Methods(sp).GetAllShippingMethodsAsync())).Single(x => x.ShipmentMethodId == id).isActive);

        await app.RunAsync(sp => Methods(sp).UpdateShippingMethodActiveAsync(id));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Methods(sp).UpdateShippingMethodActiveAsync(id)));
        Assert.True((await app.RunAsync(sp => Methods(sp).GetAllShippingMethodsAsync())).Single(x => x.ShipmentMethodId == id).isActive);

        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Methods(sp).UpdateShippingMethodActiveAsync(99)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Methods(sp).UpdateShippingMethodDeActiveAsync(99)));
    }

    // Đơn đã mua label → carrier báo đang giao: Admin thấy shipment + phí thật; tracking chỉ chủ đơn và Admin xem
    [Fact]
    public async Task Order_shipments_and_tracking_history_are_visible_to_the_owner_and_admin_only()
    {
        var ready = await LabelPurchaseIdempotencyTests.ReadyForLabelAsync();
        await using var app = ready.App;
        await app.RunAsync(sp => sp.GetRequiredService<IPackingService>().BuyLabelAsync(ready.ShipmentId, ready.RateId, default));

        string trackingCode;
        await using (var db = app.CreateDbContext())
            trackingCode = (await db.Set<OrderWarehouseShipmentParcelProvider>().AsNoTracking()
                .FirstAsync(x => x.TrackingNumber != null)).TrackingNumber!;

        var applied = await app.RunAsync(sp => sp.GetRequiredService<IShipmentTrackingService>().ApplyCarrierTrackingUpdateAsync(
            new CarrierTrackingUpdate { TrackingCode = trackingCode, Status = ShipmentStatus.InTransit, Description = "Picked up", OccurredAt = DateTime.UtcNow },
            default));
        Assert.True(applied);

        app.ActAs(1, "Admin");
        var shipments = await app.RunAsync(sp => sp.GetRequiredService<IShipmentService>().GetOrderShipmentsAsync(ready.OrderId));
        var shipment = Assert.Single(shipments, x => x.Id == ready.ShipmentId);
        Assert.True(shipment.ParcelCount > 0);
        Assert.True(shipment.ItemQuantity > 0);
        Assert.True(shipment.ActualShippingCost > 0);
        Assert.Empty(await app.RunAsync(sp => sp.GetRequiredService<IShipmentService>().GetOrderShipmentsAsync(999)));

        Task<List<ShipmentTrackingEvent>> Events() => app.RunAsync(sp =>
            sp.GetRequiredService<IShipmentTrackingService>().GetOrderTrackingEventsAsync(ready.OrderId));

        Assert.Contains(await Events(), x => x.status == ShipmentStatus.InTransit);

        app.ActAs(3, "Customer");
        Assert.Contains(await Events(), x => x.status == ShipmentStatus.InTransit);

        app.ActAs(2, "Customer");
        await Assert.ThrowsAsync<ForbiddenException>(Events);
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp =>
            sp.GetRequiredService<IShipmentTrackingService>().GetOrderTrackingEventsAsync(999)));
    }
}
