using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace backend.Tests.Notifications;

// N1 (s13): sự kiện nghiệp vụ vào outbox trong cùng transaction → dispatcher → rule → thông báo in-app + đẩy realtime.
public class NotificationWorkflowTests
{
    private const int CustomerId = 3;
    private const int AdminId = 1;
    private const int WarehouseRoleId = 4;

    private static Task<int> DispatchAsync(AppHarness app) =>
        app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());

    private static async Task<List<DomainEventOutboxMessage>> OutboxAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<DomainEventOutboxMessage>().AsNoTracking().OrderBy(x => x.Id).ToListAsync();
    }

    private static async Task<List<(int UserId, NotificationTypes Type)>> InboxAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        return (await db.UserNotifications.AsNoTracking().Include(x => x.Notification).OrderBy(x => x.Id).ToListAsync())
            .Select(x => (x.UserId, x.Notification.NotificationType)).ToList();
    }

    [Fact]
    public async Task Order_lifecycle_notifies_the_customer_the_shop_and_the_assigned_warehouse_staff_once()
    {
        var (app, orderId) = await PlacePaidOrderAsync();
        await using var _ = app;

        // Đặt hàng (tường minh) + thanh toán (suy từ thay đổi Order.PaymentStatus) đã vào outbox
        var types = (await OutboxAsync(app)).Select(x => x.Type).ToList();
        Assert.Contains(nameof(OrderPlaced), types);
        Assert.Contains(nameof(OrderPaymentStatusChanged), types);

        await DispatchAsync(app);
        var inbox = await InboxAsync(app);
        Assert.Contains((CustomerId, NotificationTypes.OrderPlaced), inbox);
        Assert.Contains((CustomerId, NotificationTypes.OrderPaid), inbox);
        Assert.Contains((AdminId, NotificationTypes.OrderNeedsConfirmation), inbox);
        Assert.All(await OutboxAsync(app), x => Assert.Equal(DomainEventOutboxStatus.Completed, x.Status));

        // Admin xác nhận → khách + nhân viên kho (role Warehouse trong DB + được phân công kho của đơn)
        await using (var db = app.CreateDbContext())
        {
            db.Set<UserRole>().Add(new UserRole { UserId = AdminId, RoleId = WarehouseRoleId, CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        await app.ActAsAdminOperatorAsync(AdminId);
        await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().ConfirmOrderAsync(orderId));
        await DispatchAsync(app);

        inbox = await InboxAsync(app);
        Assert.Contains((CustomerId, NotificationTypes.OrderConfirmed), inbox);
        Assert.Contains((AdminId, NotificationTypes.PackingTaskAssigned), inbox);
        Assert.Contains(app.Pushes.Pushed, x => x.UserId == CustomerId && x.Type == NotificationTypes.OrderConfirmed);

        // Gửi lại cùng sự kiện (vd. dispatcher crash sau khi gửi): không tạo thông báo thứ hai
        var before = inbox.Count;
        await using (var db = app.CreateDbContext())
        {
            foreach (var row in db.Set<DomainEventOutboxMessage>())
                row.Status = DomainEventOutboxStatus.Pending;
            await db.SaveChangesAsync();
        }
        await DispatchAsync(app);
        Assert.Equal(before, (await InboxAsync(app)).Count);

        // API của khách: danh sách (mới nhất trước, có id để xóa) + số chưa đọc
        app.ActAs(CustomerId, "Customer");
        var mine = await app.RunAsync(sp => sp.GetRequiredService<INotificationService>().GetMyNotificationsAsync());
        Assert.Equal(3, mine.Count);
        Assert.Equal(NotificationTypes.OrderConfirmed, mine[0].Notificationtype);
        Assert.All(mine, x => Assert.True(x.UserNotificationId > 0));
        Assert.Equal(3, await app.RunAsync(sp => sp.GetRequiredService<INotificationService>().CountMyUnreadAsync()));
        await app.RunAsync(sp => sp.GetRequiredService<INotificationService>().ReadAllAsync());
        Assert.Equal(0, await app.RunAsync(sp => sp.GetRequiredService<INotificationService>().CountMyUnreadAsync()));
    }

    [Fact]
    public async Task Rolled_back_changes_emit_no_event()
    {
        await using var app = new AppHarness();
        app.SaveFailure.FailNextSave = true;

        // Cùng DbContext DI (có interceptor): lưu thất bại thì sự kiện suy ra cũng không được lưu
        await Assert.ThrowsAnyAsync<Exception>(() => app.RunAsync(async sp =>
        {
            var db = sp.GetRequiredService<ef.StoreDbContext>();
            (await db.Orders.FirstAsync()).OrderFulfillmentStatus = OrderFulfillmentStatus.Cancelled;
            await db.SaveChangesAsync();
        }));

        Assert.Empty(await OutboxAsync(app));
    }

    private sealed class FailingHandler : IDomainEventHandler<OrderPlaced>
    {
        public Task HandleAsync(OrderPlaced domainEvent, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("provider down");
    }

    [Fact]
    public async Task Failed_handlers_are_retried_with_backoff_and_give_up_after_the_limit()
    {
        using var sqlite = new SqliteTestDb();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped(_ => sqlite.CreateContext());
        services.AddSingleton<IDomainEventDispatcher, DomainEventDispatcher>();
        services.AddScoped<IDomainEventHandler<OrderPlaced>, FailingHandler>();
        await using var provider = services.BuildServiceProvider();

        await using (var db = sqlite.CreateContext())
        {
            db.Set<DomainEventOutboxMessage>().Add(DomainEventOutbox.ToMessage(new OrderPlaced(1, CustomerId)));
            await db.SaveChangesAsync();
        }

        var dispatcher = provider.GetRequiredService<IDomainEventDispatcher>();
        Assert.Equal(0, await dispatcher.DispatchDueAsync());

        await using (var db = sqlite.CreateContext())
        {
            var row = await db.Set<DomainEventOutboxMessage>().SingleAsync();
            Assert.Equal((DomainEventOutboxStatus.Pending, 1, "provider down"), (row.Status, row.Attempts, row.LastError));
            Assert.True(row.NextAttemptAt > DateTime.UtcNow);

            // Chưa đến hạn: không chạy lại
            Assert.Equal(0, await dispatcher.DispatchDueAsync());
            Assert.Equal(1, (await db.Set<DomainEventOutboxMessage>().AsNoTracking().SingleAsync()).Attempts);

            row.Attempts = DomainEventDispatcher.MaxAttempts - 1;
            row.NextAttemptAt = null;
            await db.SaveChangesAsync();
        }

        await dispatcher.DispatchDueAsync();
        await using (var db = sqlite.CreateContext())
            Assert.Equal(DomainEventOutboxStatus.Failed, (await db.Set<DomainEventOutboxMessage>().SingleAsync()).Status);
    }

    // Đơn VNPay đã thanh toán qua IPN ký thật của harness (chưa xác nhận)
    internal static async Task<(AppHarness App, int OrderId)> PlacePaidOrderAsync()
    {
        var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);

        app.ActAs(CustomerId, "Customer");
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
        return (app, placed.OrderId);
    }
}
