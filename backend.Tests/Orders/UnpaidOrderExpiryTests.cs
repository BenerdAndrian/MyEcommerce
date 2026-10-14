using backend.Tests.Infrastructure;
using es;

namespace backend.Tests.Orders;

public class UnpaidOrderExpiryTests
{
    private static readonly DateTime Now = new(2026, 10, 14, 12, 0, 0, DateTimeKind.Utc);
    private static readonly UnpaidOrderOptions Options = new() { TimeoutMinutes = 60, ActivePaymentGraceMinutes = 20 };

    private static readonly PaymentMethods Online = new() { PaymentName = "VNPay", PaymentCode = "VNPAY", PaymentMethodType = PaymentMethodType.Online };
    private static readonly PaymentMethods Cod = new() { PaymentName = "COD", PaymentCode = "COD", PaymentMethodType = PaymentMethodType.Cod };

    private static Order Order(int ageMinutes, OrderFulfillmentStatus status = OrderFulfillmentStatus.PendingConfirmation) =>
        new() { CreatedAt = Now.AddMinutes(-ageMinutes), OrderFulfillmentStatus = status, PaymentStatus = PaymentStatus.Pending };

    private static Payment Payment(PaymentStatus status = PaymentStatus.Pending) => new() { PaymentStatus = status };

    [Fact]
    public void Old_unpaid_online_order_expires()
    {
        Assert.True(UnpaidOrderExpiryRules.ShouldExpire(Order(61), Payment(), Online, [], Now, Options));
    }

    [Fact]
    public void Young_order_cod_paid_or_confirmed_orders_never_expire()
    {
        Assert.False(UnpaidOrderExpiryRules.ShouldExpire(Order(30), Payment(), Online, [], Now, Options));
        Assert.False(UnpaidOrderExpiryRules.ShouldExpire(Order(500), Payment(), Cod, [], Now, Options));
        Assert.False(UnpaidOrderExpiryRules.ShouldExpire(Order(500), Payment(PaymentStatus.Paid), Online, [], Now, Options));
        Assert.False(UnpaidOrderExpiryRules.ShouldExpire(Order(500, OrderFulfillmentStatus.Confirmed), Payment(), Online, [], Now, Options));
        Assert.False(UnpaidOrderExpiryRules.ShouldExpire(Order(500, OrderFulfillmentStatus.Cancelled), Payment(), Online, [], Now, Options));
    }

    [Fact]
    public void Recent_payment_link_postpones_expiry_but_old_or_failed_links_do_not()
    {
        var recent = new PaymentTransaction { PaymentStatus = PaymentStatus.Pending, CreatedAt = Now.AddMinutes(-5) };
        var old = new PaymentTransaction { PaymentStatus = PaymentStatus.Pending, CreatedAt = Now.AddMinutes(-40) };
        var failedRecent = new PaymentTransaction { PaymentStatus = PaymentStatus.Failed, CreatedAt = Now.AddMinutes(-5) };

        Assert.False(UnpaidOrderExpiryRules.ShouldExpire(Order(90), Payment(), Online, [recent], Now, Options));
        Assert.True(UnpaidOrderExpiryRules.ShouldExpire(Order(90), Payment(), Online, [old, failedRecent], Now, Options));
    }

    [Fact]
    public async Task Repository_finds_only_old_pending_online_orders()
    {
        using var db = new SqliteTestDb();
        using var context = db.CreateContext();

        Order Add(int ageMinutes, int paymentMethodId, PaymentStatus paymentStatus, OrderFulfillmentStatus status, int? expiresInMinutes = null)
        {
            var order = new Order
            {
                UserID = 3,
                ReceiverName = "A",
                ReceiverPhone = "1",
                ShippingAddress = "x",
                ShippingAddressDetail = "x",
                ShippingCountryId = CountrySeedData.VietnamId,
                ShippingMethodId = 1,
                CreatedAt = Now.AddMinutes(-ageMinutes),
                PaymentExpiresAt = expiresInMinutes.HasValue ? Now.AddMinutes(expiresInMinutes.Value) : null,
                OrderFulfillmentStatus = status,
                PaymentStatus = paymentStatus
            };
            context.Add(order);
            context.SaveChanges();
            context.Add(new Payment { OrderId = order.Id, PaymentMethodId = paymentMethodId, PaymentStatus = paymentStatus, Amount = 1 });
            context.SaveChanges();
            return order;
        }

        // Seed: PaymentMethods 1 = COD, 2 = VNPAY (Online)
        var expired = Add(120, 2, PaymentStatus.Pending, OrderFulfillmentStatus.PendingConfirmation);
        Add(10, 2, PaymentStatus.Pending, OrderFulfillmentStatus.PendingConfirmation);    // too young
        Add(120, 1, PaymentStatus.Pending, OrderFulfillmentStatus.PendingConfirmation);   // COD
        Add(120, 2, PaymentStatus.Paid, OrderFulfillmentStatus.PendingConfirmation);      // paid
        Add(120, 2, PaymentStatus.Pending, OrderFulfillmentStatus.Cancelled);             // already cancelled

        // Hạn chốt lúc tạo đơn thắng cấu hình hiện hành: đơn cũ có hạn dài chưa hết hạn,
        // đơn mới có hạn ngắn đã hết hạn
        Add(120, 2, PaymentStatus.Pending, OrderFulfillmentStatus.PendingConfirmation, expiresInMinutes: 30);
        var snapshotExpired = Add(10, 2, PaymentStatus.Pending, OrderFulfillmentStatus.PendingConfirmation, expiresInMinutes: -1);

        var ids = await new OrderRepository(context).GetUnpaidOnlineOrderIdsExpiredAsync(Now, Now.AddMinutes(-60), 50);

        Assert.Equal([expired.Id, snapshotExpired.Id], ids);
    }

    [Fact]
    public void Payment_deadline_snapshot_overrides_the_legacy_timeout()
    {
        var order = Order(500);
        order.PaymentExpiresAt = Now.AddMinutes(1);
        Assert.False(UnpaidOrderExpiryRules.ShouldExpire(order, Payment(), Online, [], Now, Options));

        order = Order(5);
        order.PaymentExpiresAt = Now;
        Assert.True(UnpaidOrderExpiryRules.ShouldExpire(order, Payment(), Online, [], Now, Options));
    }

    [Fact]
    public void Reconcile_backoff_doubles_from_the_worker_interval_and_is_capped()
    {
        var options = new UnpaidOrderOptions { IntervalMinutes = 5, ReconcileMaxBackoffMinutes = 60 };
        Assert.Equal(
            new[] { 5d, 10d, 20d, 40d, 60d, 60d },
            Enumerable.Range(1, 6).Select(n => UnpaidOrderExpiryRules.ReconcileBackoff(n, options).TotalMinutes));
        Assert.Equal(60d, UnpaidOrderExpiryRules.ReconcileBackoff(500, options).TotalMinutes);
    }
}
