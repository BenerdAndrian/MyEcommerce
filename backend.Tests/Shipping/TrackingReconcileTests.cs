using backend.Tests.Infrastructure;
using backend.Tests.Workflows;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Shipping;

// s14: webhook carrier bị mất → kiện không bao giờ "Đã giao", khách không nhận được thông báo, hạn after-sale không
// bắt đầu. Đối soát định kỳ hỏi trạng thái hiện tại (chỉ đọc) cho kiện lâu không cập nhật và áp qua đường webhook.
public class TrackingReconcileTests
{
    private static ITrackingReconcileService Reconcile(IServiceProvider sp) => sp.GetRequiredService<ITrackingReconcileService>();

    private static async Task<(AppHarness App, int OrderId, string TrackingNumber)> LabelledOrderAsync()
    {
        var r = await LabelPurchaseIdempotencyTests.ReadyForLabelAsync();
        await r.App.RunAsync(sp => sp.GetRequiredService<IPackingService>().BuyLabelAsync(r.ShipmentId, r.RateId, default));

        await using var db = r.App.CreateDbContext();
        var tracking = await db.Set<OrderWarehouseShipmentParcelProvider>().AsNoTracking()
            .Where(x => x.Parcel.OrderWarehouseShipmentId == r.ShipmentId)
            .Select(x => x.TrackingNumber!)
            .SingleAsync();
        return (r.App, r.OrderId, tracking);
    }

    private static async Task<(ParcelStatus Parcel, OrderFulfillmentStatus Order)> StateAsync(AppHarness app, int orderId, string tracking)
    {
        await using var db = app.CreateDbContext();
        var parcel = await db.Set<OrderWarehouseShipmentParcelProvider>().AsNoTracking()
            .Where(x => x.TrackingNumber == tracking).Select(x => x.Parcel.Status).SingleAsync();
        var order = await db.Orders.AsNoTracking().Where(x => x.Id == orderId).Select(x => x.OrderFulfillmentStatus).SingleAsync();
        return (parcel, order);
    }

    [Fact]
    public async Task Stale_labelled_parcels_are_polled_and_moved_forward_like_a_webhook_until_they_are_final()
    {
        var (app, orderId, tracking) = await LabelledOrderAsync();
        await using var _ = app;
        var now = DateTime.UtcNow;

        // Label vừa mua: chưa đến lúc hỏi (mặc định 6 h không cập nhật)
        Assert.Empty(await app.RunAsync(sp => Reconcile(sp).GetDueAsync(0, now, 50, default)));

        var later = now.AddHours(7);
        var due = Assert.Single(await app.RunAsync(sp => Reconcile(sp).GetDueAsync(0, later, 50, default)));
        Assert.Equal((tracking, "EasyPost"), (due.TrackingNumber, due.ProviderCode));

        // Carrier chưa trả lời được → không đổi gì
        Assert.False(await app.RunAsync(sp => Reconcile(sp).ReconcileAsync(due, default)));
        Assert.Equal(ParcelStatus.LabelPurchased, (await StateAsync(app, orderId, tracking)).Parcel);

        app.Tracking.Statuses[tracking] = ShipmentStatus.InTransit;
        Assert.True(await app.RunAsync(sp => Reconcile(sp).ReconcileAsync(due, default)));
        Assert.Equal(ParcelStatus.InTransit, (await StateAsync(app, orderId, tracking)).Parcel);

        // Vừa có sự kiện tracking → không hỏi lại ngay; lâu không cập nhật → hỏi tiếp
        Assert.Empty(await app.RunAsync(sp => Reconcile(sp).GetDueAsync(0, DateTime.UtcNow.AddHours(1), 50, default)));
        due = Assert.Single(await app.RunAsync(sp => Reconcile(sp).GetDueAsync(0, DateTime.UtcNow.AddHours(7), 50, default)));

        app.Tracking.Statuses[tracking] = ShipmentStatus.Delivered;
        Assert.True(await app.RunAsync(sp => Reconcile(sp).ReconcileAsync(due, default)));
        Assert.Equal((ParcelStatus.Delivered, OrderFulfillmentStatus.Delivered), await StateAsync(app, orderId, tracking));

        // Trạng thái cuối: không hỏi nữa; trả lời lặp lại không áp lần 2
        Assert.Empty(await app.RunAsync(sp => Reconcile(sp).GetDueAsync(0, DateTime.UtcNow.AddDays(3), 50, default)));
        Assert.False(await app.RunAsync(sp => Reconcile(sp).ReconcileAsync(due, default)));
    }

    [Fact]
    public async Task Cursor_paging_skips_already_seen_parcels_and_unknown_providers_are_ignored()
    {
        var (app, _, tracking) = await LabelledOrderAsync();
        await using var __ = app;
        var later = DateTime.UtcNow.AddHours(7);

        var due = Assert.Single(await app.RunAsync(sp => Reconcile(sp).GetDueAsync(0, later, 50, default)));
        Assert.Empty(await app.RunAsync(sp => Reconcile(sp).GetDueAsync(due.ParcelProviderId, later, 50, default)));

        app.Tracking.Statuses[tracking] = ShipmentStatus.Delivered;
        Assert.False(await app.RunAsync(sp => Reconcile(sp).ReconcileAsync(due with { ProviderCode = "NoSuchCarrier" }, default)));
        Assert.DoesNotContain(tracking, app.Tracking.Queried);

        // Carrier lỗi tạm thời: ném ra để worker ghi log và thử ở vòng sau, không đổi trạng thái
        app.Tracking.Fail = true;
        await Assert.ThrowsAsync<HttpRequestException>(() => app.RunAsync(sp => Reconcile(sp).ReconcileAsync(due, default)));
    }
}
