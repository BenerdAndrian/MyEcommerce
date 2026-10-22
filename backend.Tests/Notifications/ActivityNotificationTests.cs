using Ecommerce.Application.Interfaces.Services;
using backend.Tests.Infrastructure;
using backend.Tests.Workflows;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Notifications;

// N2 (s14): yêu cầu hủy, đổi/trả, hoàn tiền phát sự kiện (outbox, cùng transaction) → đúng người nhận:
// khách, Admin (shop), nhân viên kho được phân công (role Warehouse trong DB + UserWarehouses).
public class ActivityNotificationTests
{
    private const int CustomerId = 3;
    private const int AdminId = 1;
    private const int WarehouseRoleId = 4;

    private static Task<int> DispatchAsync(AppHarness app) =>
        app.RunAsync(sp => sp.GetRequiredService<IDomainEventDispatcher>().DispatchDueAsync());

    private static async Task<List<(int UserId, NotificationTypes Type, string Message)>> InboxAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        return (await db.UserNotifications.AsNoTracking().Include(x => x.Notification).OrderBy(x => x.Id).ToListAsync())
            .Select(x => (x.UserId, x.Notification.NotificationType, x.Notification.Message)).ToList();
    }

    private static async Task<List<NotificationTypes>> TypesForAsync(AppHarness app, int userId) =>
        (await InboxAsync(app)).Where(x => x.UserId == userId).Select(x => x.Type).ToList();

    // Admin cũng là nhân viên kho được phân công (shop một kho, seed-data.md §11)
    private static async Task GrantWarehouseRoleAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        db.Set<UserRole>().Add(new UserRole { UserId = AdminId, RoleId = WarehouseRoleId, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
    }

    private static ICancelRequestService Cancels(IServiceProvider sp) => sp.GetRequiredService<ICancelRequestService>();
    private static IAfterSalesService AfterSales(IServiceProvider sp) => sp.GetRequiredService<IAfterSalesService>();
    private static IPaymentRefundService Refunds(IServiceProvider sp) => sp.GetRequiredService<IPaymentRefundService>();

    [Fact]
    public async Task Cancel_request_on_a_labelled_order_notifies_the_shop_then_the_customer_and_warehouse_when_rejected()
    {
        var r = await LabelPurchaseIdempotencyTests.ReadyForLabelAsync();
        var app = r.App;
        await using var _ = app;
        await GrantWarehouseRoleAsync(app);
        app.Carrier.CreatesOrdersAtPurchase = true;
        var rates = await app.RunAsync(sp => sp.GetRequiredService<IPackingService>().GetRatesAsync(r.ShipmentId, default));
        await app.RunAsync(sp => sp.GetRequiredService<IPackingService>().BuyLabelAsync(
            r.ShipmentId, rates.AvailableRates!.Rates.OrderBy(x => x.Rate).First().RateId, default));
        await DispatchAsync(app);
        var before = (await InboxAsync(app)).Count;

        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => Cancels(sp).CancelOrderRequestAsync(r.OrderId, new CancelOrderRequestDto { Content = "đổi ý" }));
        await DispatchAsync(app);

        var inbox = (await InboxAsync(app)).Skip(before).ToList();
        Assert.Contains(inbox, x => x.UserId == CustomerId && x.Type == NotificationTypes.CancelRequestCreated);
        Assert.Contains(inbox, x => x.UserId == AdminId && x.Type == NotificationTypes.CancelRequestCreated);
        Assert.DoesNotContain(inbox, x => x.Type == NotificationTypes.OrderCancelled);   // chưa hủy: chờ admin

        await app.ActAsAdminOperatorAsync(AdminId);
        var request = Assert.Single(await app.RunAsync(sp => Cancels(sp).GetAllCancelRequestAsync()));
        Assert.True((await app.RunAsync(sp => Cancels(sp).VoidShippingPurchasesAsync(request.CancellationRequestId, default))).Success);
        await app.RunAsync(sp => Cancels(sp).RejectCancelRequest(request.CancellationRequestId, "Đơn đã bàn giao cho đơn vị vận chuyển"));
        await DispatchAsync(app);

        inbox = (await InboxAsync(app)).Skip(before).ToList();
        Assert.Contains(inbox, x => x.UserId == CustomerId && x.Type == NotificationTypes.CancelRequestRejected);
        Assert.Contains(inbox, x => x.UserId == AdminId && x.Type == NotificationTypes.ShippingLabelNeedsReplacement);
    }

    [Fact]
    public async Task Refund_of_a_cancelled_paid_order_notifies_the_shop_to_approve_and_the_customer_with_the_amount_once()
    {
        var (app, orderId) = await NotificationWorkflowTests.PlacePaidOrderAsync();
        await using var _ = app;

        // Chưa có label → hủy ngay → nghĩa vụ hoàn (cùng transaction) → Admin được báo cần duyệt
        await app.RunAsync(sp => Cancels(sp).CancelOrderRequestAsync(orderId, new CancelOrderRequestDto { Content = "đổi ý" }));
        await DispatchAsync(app);
        Assert.Contains(NotificationTypes.OrderCancelled, await TypesForAsync(app, CustomerId));
        Assert.Contains(NotificationTypes.RefundPending, await TypesForAsync(app, AdminId));

        app.ActAs(AdminId, "Admin");
        var refund = Assert.Single(await app.RunAsync(sp => Refunds(sp).GetAsync(PaymentRefundStatus.Pending, 50)));
        await app.RunAsync(sp => Refunds(sp).ApproveAsync(refund.Id, null));
        await DispatchAsync(app);
        Assert.DoesNotContain(NotificationTypes.RefundCompleted, await TypesForAsync(app, CustomerId));   // duyệt chưa phải tiền đã về

        await app.RunAsync(sp => Refunds(sp).CompleteAsync(refund.Id, new CompletePaymentRefundDto { ProviderReference = "MERCHANT-REF-1" }));
        await DispatchAsync(app);

        // Một thông báo hoàn tiền có số tiền; không còn thông báo trùng theo PaymentStatus của đơn
        var refunded = (await InboxAsync(app)).Where(x => x.UserId == CustomerId &&
            x.Type is NotificationTypes.RefundCompleted or NotificationTypes.OrderRefunded).ToList();
        var notice = Assert.Single(refunded);
        Assert.Equal(NotificationTypes.RefundCompleted, notice.Type);
        Assert.Contains(refund.Amount.ToString("#,0.##", System.Globalization.CultureInfo.InvariantCulture), notice.Message);
        Assert.Contains($"#{orderId}", notice.Message);
    }

    [Fact]
    public async Task Return_journey_notifies_each_step_to_the_customer_the_shop_and_the_receiving_warehouse()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        await GrantWarehouseRoleAsync(app);
        await DispatchAsync(app);
        var before = (await InboxAsync(app)).Count;

        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId);
        await DispatchAsync(app);

        // Sự kiện tạo mới mang Id thật (ghi sau khi request có Id, cùng transaction)
        await using (var db = app.CreateDbContext())
        {
            var requested = await db.Set<DomainEventOutboxMessage>().AsNoTracking().SingleAsync(x => x.Type == nameof(AfterSaleRequested));
            Assert.Equal(afterSaleId, ((AfterSaleRequested)DomainEventTypeRegistry.Deserialize(requested.Type, requested.Payload)).AfterSaleId);
        }

        var inbox = (await InboxAsync(app)).Skip(before).ToList();
        Assert.Contains(inbox, x => x.UserId == AdminId && x.Type == NotificationTypes.AfterSaleRequested);
        Assert.Contains(inbox, x => x.UserId == CustomerId && x.Type == NotificationTypes.AfterSaleRequested);
        Assert.Contains(inbox, x => x.UserId == CustomerId && x.Type == NotificationTypes.AfterSaleApproved);
        Assert.Contains(inbox, x => x.UserId == AdminId && x.Type == NotificationTypes.AfterSaleReturnIncoming);

        await AfterSaleLogisticsWorkflowTests.ShipReturnToWarehouseAsync(app, afterSaleId);
        await DispatchAsync(app);
        Assert.Contains(NotificationTypes.AfterSaleReturnReceived, await TypesForAsync(app, CustomerId));

        await app.RunAsync(sp => AfterSales(sp).ApproveInspection(afterSaleId, "đạt"));
        await DispatchAsync(app);

        var customer = await TypesForAsync(app, CustomerId);
        Assert.Contains(NotificationTypes.AfterSaleInspected, customer);
        Assert.Contains(NotificationTypes.AfterSaleCompleted, customer);
        Assert.Contains(NotificationTypes.RefundPending, await TypesForAsync(app, AdminId));

        // Mỗi bước chỉ báo một lần cho mỗi người
        var afterSaleNotices = (await InboxAsync(app)).Skip(before).Select(x => (x.UserId, x.Type)).ToList();
        Assert.Equal(afterSaleNotices.Distinct().Count(), afterSaleNotices.Count);
    }

    [Fact]
    public async Task Failed_inspection_asks_the_customer_to_pay_and_tells_the_warehouse_to_ship_back_after_payment()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        await GrantWarehouseRoleAsync(app);
        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId);
        await AfterSaleLogisticsWorkflowTests.ShipReturnToWarehouseAsync(app, afterSaleId);

        await app.RunAsync(sp => AfterSales(sp).RejectInspection(afterSaleId, "trầy xước", InspectionReason.CustomerDamage));
        await DispatchAsync(app);

        var paymentNotice = Assert.Single(await InboxAsync(app), x => x.UserId == CustomerId && x.Type == NotificationTypes.AfterSalePaymentRequired);
        Assert.Contains("phí gửi trả", paymentNotice.Message);
        Assert.DoesNotContain(NotificationTypes.AfterSaleReadyToShip, await TypesForAsync(app, AdminId));

        await AfterSaleLogisticsWorkflowTests.PayAfterSaleAsync(app, afterSaleId);
        await DispatchAsync(app);

        Assert.Contains(NotificationTypes.AfterSaleReadyToShip, await TypesForAsync(app, AdminId));
        Assert.Contains(await InboxAsync(app), x => x.UserId == CustomerId && x.Message.Contains("Đã nhận phí gửi trả"));
    }

    [Fact]
    public async Task Overdue_handover_notifies_the_shop_and_an_extension_notifies_the_customer()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId);

        // Test setup: hạn bàn giao đã qua (context không có interceptor → không phát sự kiện gia hạn)
        await using (var db = app.CreateDbContext())
        {
            var afterSale = await db.Set<AfterSales>().SingleAsync(x => x.Id == afterSaleId);
            afterSale.ReturnHandoverDeadline = DateTime.UtcNow.AddDays(-1);
            await db.SaveChangesAsync();
        }

        Assert.Equal(1, await app.RunAsync(sp => AfterSales(sp).FlagOverdueReturnHandoversAsync(default)));
        await DispatchAsync(app);
        Assert.Contains(NotificationTypes.AfterSaleHandoverOverdue, await TypesForAsync(app, AdminId));
        Assert.DoesNotContain(NotificationTypes.AfterSaleHandoverExtended, await TypesForAsync(app, CustomerId));

        await app.RunAsync(sp => AfterSales(sp).ExtendReturnHandoverAsync(afterSaleId, 3, "carrier tới trễ", default));
        await DispatchAsync(app);
        Assert.Contains(NotificationTypes.AfterSaleHandoverExtended, await TypesForAsync(app, CustomerId));
    }

    [Fact]
    public async Task Rejecting_a_request_needs_a_reason_that_the_customer_sees_in_the_notice_detail_and_list()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        var afterSaleId = await AfterSaleLogisticsWorkflowTests.CreateReturnAsync(app, orderId, approve: false);

        app.ActAs(AdminId, "Admin");
        await Assert.ThrowsAsync<BadRequestException>(() =>
            app.RunAsync(sp => AfterSales(sp).RejectAfterSalesRequestAsync(afterSaleId, "  ", default)));

        var rejected = await app.RunAsync(sp => AfterSales(sp).RejectAfterSalesRequestAsync(afterSaleId, "  Sản phẩm đã qua sử dụng  ", default));
        Assert.Equal(AfterSaleRequestStatus.Declined, rejected.AfterSaleRequestStatus);
        Assert.Equal("Sản phẩm đã qua sử dụng", rejected.ResolutionNote);

        // Đã từ chối thì không từ chối lại (lý do không bị ghi đè)
        await Assert.ThrowsAsync<BadRequestException>(() =>
            app.RunAsync(sp => AfterSales(sp).RejectAfterSalesRequestAsync(afterSaleId, "lý do khác", default)));

        await DispatchAsync(app);
        var notice = Assert.Single(await InboxAsync(app), x => x.UserId == CustomerId && x.Type == NotificationTypes.AfterSaleDeclined);
        Assert.Contains("Sản phẩm đã qua sử dụng", notice.Message);

        app.ActAs(CustomerId, "Customer");
        var detail = await app.RunAsync(sp => AfterSales(sp).GetAfterSalesByIdAsync(afterSaleId, default));
        Assert.Equal("Sản phẩm đã qua sử dụng", detail.ResolutionNote);
        var mine = await app.RunAsync(sp => AfterSales(sp).GetMyAfterSalesAsync(new AfterSalesQueryDto(), default));
        var row = Assert.Single(mine.Items, x => x.AfterSaleId == afterSaleId);
        Assert.Equal(AfterSaleRequestStatus.Declined, row.AfterSaleRequestStatus);
        Assert.Equal("Sản phẩm đã qua sử dụng", row.ResolutionNote);
    }
}
