using backend.Tests.Infrastructure;
using backend.Tests.Workflows;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Shipping;

// User 2026-10-31 (sau live GHN LYLNGU): (1) hành trình giữ cả trạng thái hãng không đổi kiện (đang tới lấy, chặng con),
// (2) hãng báo mất / hỏng → báo Admin + kho, khách không thấy dòng sự cố, (3) label quá hạn chưa lấy → báo một lần mỗi label.
public class CarrierTimelineAndAlertsTests
{
    private const int AdminId = 1;
    private const int CustomerId = 3;

    private static Task<bool> TrackAsync(AppHarness app, string code, ShipmentStatus status, string description, DateTime? at = null) =>
        app.RunAsync(sp => sp.GetRequiredService<IShipmentTrackingService>().ApplyCarrierTrackingUpdateAsync(
            new CarrierTrackingUpdate { TrackingCode = code, Status = status, Description = description, OccurredAt = at ?? DateTime.UtcNow }, default));

    private static async Task<List<(ShipmentStatus Status, string? Description)>> TimelineAsync(AppHarness app, int orderId)
    {
        await using var db = app.CreateDbContext();
        return (await db.ShipmentTrackingEvent.AsNoTracking().Where(x => x.OrderWarehouseShipment.OrderWarehouse.OrderId == orderId)
            .OrderBy(x => x.Id).ToListAsync()).Select(x => (x.status, x.Description)).ToList();
    }

    private static async Task<List<(int UserId, NotificationTypes Type)>> InboxAsync(AppHarness app)
    {
        await app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());
        await using var db = app.CreateDbContext();
        return (await db.UserNotifications.AsNoTracking().Include(x => x.Notification).ToListAsync())
            .Select(x => (x.UserId, x.Notification.NotificationType)).ToList();
    }

    private static async Task<ParcelStatus> ParcelStatusAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        return (await db.Set<Parcel>().AsNoTracking().SingleAsync()).Status;
    }

    [Fact]
    public async Task Carrier_sub_steps_are_kept_once_and_an_exception_alerts_staff_but_stays_hidden_from_the_customer()
    {
        var (app, orderId, code) = await OrderLifecycleWorkflowTests.LabelledOrderAsync();
        await using var _ = app;
        var t0 = DateTime.UtcNow.AddMinutes(-30);

        // Đang tới lấy: chỉ hành trình, kiện vẫn chờ lấy; callback lặp không thêm dòng
        Assert.False(await TrackAsync(app, code, ShipmentStatus.PickUpScheduled, "GHN: picking", t0));
        Assert.False(await TrackAsync(app, code, ShipmentStatus.PickUpScheduled, "GHN: picking", t0));
        Assert.Equal(ParcelStatus.LabelPurchased, await ParcelStatusAsync(app));

        Assert.True(await TrackAsync(app, code, ShipmentStatus.InTransit, "GHN: picked", t0.AddMinutes(5)));
        // Chặng con cùng trạng thái kiện: ghi; lặp: bỏ; đã lấy rồi mà báo "đang tới lấy" (cũ): bỏ
        Assert.False(await TrackAsync(app, code, ShipmentStatus.InTransit, "GHN: storing", t0.AddMinutes(8)));
        Assert.False(await TrackAsync(app, code, ShipmentStatus.InTransit, "GHN: storing", t0.AddMinutes(9)));
        Assert.False(await TrackAsync(app, code, ShipmentStatus.PickUpScheduled, "GHN: picking", t0.AddMinutes(10)));

        // Sự cố: hành trình + báo Admin / kho, kiện không đổi
        Assert.False(await TrackAsync(app, code, ShipmentStatus.Exception, "GHN: lost", t0.AddMinutes(12)));
        Assert.False(await TrackAsync(app, code, ShipmentStatus.Exception, "GHN: lost", t0.AddMinutes(12)));
        Assert.Equal(ParcelStatus.InTransit, await ParcelStatusAsync(app));

        Assert.Equal(
            [(ShipmentStatus.PickUpScheduled, "GHN: picking"), (ShipmentStatus.InTransit, "GHN: picked"),
             (ShipmentStatus.InTransit, "GHN: storing"), (ShipmentStatus.Exception, "GHN: lost")],
            await TimelineAsync(app, orderId));

        var inbox = await InboxAsync(app);
        Assert.Single(inbox, x => x.UserId == AdminId && x.Type == NotificationTypes.CarrierShipmentException);
        Assert.DoesNotContain(inbox, x => x.UserId == CustomerId && x.Type == NotificationTypes.CarrierShipmentException);

        // Khách không thấy dòng sự cố; Admin thấy
        app.ActAs(CustomerId, "Customer");
        var customerView = await app.RunAsync(sp => sp.GetRequiredService<IShipmentTrackingService>().GetOrderTrackingEventsAsync(orderId));
        Assert.Equal(3, customerView.Count);
        Assert.DoesNotContain(customerView, x => x.status == ShipmentStatus.Exception);
        app.ActAs(AdminId, "Admin");
        Assert.Equal(4, (await app.RunAsync(sp => sp.GetRequiredService<IShipmentTrackingService>().GetOrderTrackingEventsAsync(orderId))).Count);

        // Hàng tìm thấy, giao tiếp được
        Assert.True(await TrackAsync(app, code, ShipmentStatus.Delivered, "GHN: delivered", t0.AddMinutes(20)));
        Assert.Equal(ParcelStatus.Delivered, await ParcelStatusAsync(app));
    }

    // Known limit fixed 2026-11-01: two parcels of one shipment reporting the same sub-step in turn — the second parcel's step was
    // compared with the first parcel's row and dropped. Rows now carry the parcel's tracking code and dedupe per parcel.
    [Fact]
    public async Task Sub_steps_of_two_parcels_in_one_shipment_are_kept_per_parcel()
    {
        var (app, orderId, codeA) = await OrderLifecycleWorkflowTests.LabelledOrderAsync();
        await using var _ = app;
        var codeB = codeA + "-B";
        await using (var db = app.CreateDbContext())
        {
            var first = await db.Set<Parcel>().AsNoTracking().SingleAsync();
            var parcelB = new Parcel { OrderWarehouseShipmentId = first.OrderWarehouseShipmentId, Status = ParcelStatus.LabelPurchased,
                ParcelWidth = first.ParcelWidth, ParcelLength = first.ParcelLength, ParcelHeight = first.ParcelHeight, ParcelWeight = first.ParcelWeight };
            db.Add(parcelB);
            await db.SaveChangesAsync();
            var provider = await db.Set<OrderWarehouseShipmentParcelProvider>().AsNoTracking().SingleAsync(x => x.TrackingNumber == codeA);
            provider.Id = 0; provider.OrderWarehouseShipmentParcelId = parcelB.Id; provider.TrackingNumber = codeB; provider.ExternalShipmentId += "-B";
            db.Add(provider);
            await db.SaveChangesAsync();
        }
        var t0 = DateTime.UtcNow.AddMinutes(-30);
        Assert.True(await TrackAsync(app, codeA, ShipmentStatus.InTransit, "GHN: picked", t0));
        Assert.True(await TrackAsync(app, codeB, ShipmentStatus.InTransit, "GHN: picked", t0.AddMinutes(1)));
        Assert.False(await TrackAsync(app, codeA, ShipmentStatus.InTransit, "GHN: storing", t0.AddMinutes(2)));
        Assert.False(await TrackAsync(app, codeB, ShipmentStatus.InTransit, "GHN: storing", t0.AddMinutes(3)));
        // Each parcel's own repeat is still dropped
        Assert.False(await TrackAsync(app, codeA, ShipmentStatus.InTransit, "GHN: storing", t0.AddMinutes(4)));
        Assert.False(await TrackAsync(app, codeB, ShipmentStatus.InTransit, "GHN: storing", t0.AddMinutes(5)));

        await using var check = app.CreateDbContext();
        var rows = await check.ShipmentTrackingEvent.AsNoTracking().Where(x => x.OrderWarehouseShipment.OrderWarehouse.OrderId == orderId)
            .OrderBy(x => x.Id).Select(x => new { x.TrackingCode, x.Description }).ToListAsync();
        Assert.Equal([(codeA, "GHN: picked"), (codeB, "GHN: picked"), (codeA, "GHN: storing"), (codeB, "GHN: storing")],
            rows.Select(x => (x.TrackingCode, x.Description)).ToList());
    }

    // Live 2026-10-31 (GHN LYLN6T → return): đơn giao thất bại bị tính thành Packing, khách vẫn gửi được yêu cầu hủy, không ai được báo
    [Fact]
    public async Task Failed_delivery_is_an_order_status_that_alerts_and_blocks_cancellation_until_redelivered()
    {
        var (app, orderId, code) = await OrderLifecycleWorkflowTests.LabelledOrderAsync();
        await using var _ = app;
        Assert.True(await TrackAsync(app, code, ShipmentStatus.InTransit, "GHN: picked"));
        Assert.True(await TrackAsync(app, code, ShipmentStatus.DeliveryFailed, "GHN: delivery_fail"));

        await using (var db = app.CreateDbContext())
        {
            var order = await db.Orders.AsNoTracking().SingleAsync(x => x.Id == orderId);
            Assert.Equal(OrderFulfillmentStatus.DeliveryFailed, order.OrderFulfillmentStatus);
            Assert.Equal(OrderWarehouseStatus.DeliveryFailed, (await db.Set<OrderWarehouse>().AsNoTracking().SingleAsync(x => x.OrderId == orderId)).Status);
        }
        var inbox = await InboxAsync(app);
        Assert.Contains(inbox, x => x.UserId == CustomerId && x.Type == NotificationTypes.OrderDeliveryFailed);
        Assert.Contains(inbox, x => x.UserId == AdminId && x.Type == NotificationTypes.OrderDeliveryFailed);

        app.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => sp.GetRequiredService<ICancelRequestService>()
            .CancelOrderRequestAsync(orderId, new CancelOrderRequestDto { Content = "không nhận được hàng" })));

        // Hãng giao lại thành công → Delivered như thường
        Assert.True(await TrackAsync(app, code, ShipmentStatus.Delivered, "GHN: delivered"));
        await using (var db = app.CreateDbContext())
            Assert.Equal(OrderFulfillmentStatus.Delivered, (await db.Orders.AsNoTracking().SingleAsync(x => x.Id == orderId)).OrderFulfillmentStatus);
    }

    [Fact]
    public async Task Overdue_pickup_alerts_once_per_label_purchase_and_respects_the_setting()
    {
        var (app, orderId, code) = await OrderLifecycleWorkflowTests.LabelledOrderAsync();
        await using var _ = app;
        Task<int> CheckAsync() => app.RunAsync(sp => sp.GetRequiredService<IShipmentPickupDelayService>().CheckAsync());
        async Task SetAsync(Action<OrderWarehouseShipment> change)
        {
            await using var db = app.CreateDbContext();
            change(await db.Set<OrderWarehouseShipment>().SingleAsync(x => x.LabelPurchasedAt != null));
            await db.SaveChangesAsync();
        }

        // Mặc định 24 h: label vừa mua chưa quá hạn
        Assert.Equal(0, await CheckAsync());
        await SetAsync(s => s.LabelPurchasedAt = DateTime.UtcNow.AddHours(-25));
        Assert.Equal(1, await CheckAsync());
        Assert.Equal(0, await CheckAsync());   // đã báo cho lần mua label này
        Assert.Single(await InboxAsync(app), x => x.UserId == AdminId && x.Type == NotificationTypes.ShipmentPickupDelayed);

        // Mua lại label (mốc mới sau lần báo) rồi lại quá hạn → báo lại
        await SetAsync(s => (s.PickupDelayAlertedAt, s.LabelPurchasedAt) = (DateTime.UtcNow.AddHours(-30), DateTime.UtcNow.AddHours(-26)));
        Assert.Equal(1, await CheckAsync());

        // 0 = tắt (shipment đang quá hạn vẫn không báo)
        await SetAsync(s => s.PickupDelayAlertedAt = null);
        await using (var db = app.CreateDbContext())
        {
            db.Set<BusinessSetting>().Add(new() { Key = BusinessSettingKeys.ShippingPickupDelayAlertHours, Value = "0", UpdatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        Assert.Equal(0, await CheckAsync());
        await using (var db = app.CreateDbContext())
        {
            (await db.Set<BusinessSetting>().SingleAsync(x => x.Key == BusinessSettingKeys.ShippingPickupDelayAlertHours)).Value = "24";
            await db.SaveChangesAsync();
        }

        // Hãng đã lấy → không còn kiện chờ → không báo
        Assert.True(await TrackAsync(app, code, ShipmentStatus.InTransit, "GHN: picked"));
        Assert.Equal(0, await CheckAsync());
    }
}
