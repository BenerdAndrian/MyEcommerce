using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace backend.Tests.Workflows;

// s15l (decision 8 / policy 18): hết hạn đổi/trả mà khách không xác nhận và không có yêu cầu mở → item tự xác nhận,
// đơn tự hoàn tất (một lượt OrderItemFinalizationWorker). Khách xác nhận từng sản phẩm: chỉ đơn của mình.
public class OrderAutoCompletionTests
{
    private const int CustomerId = 3;

    private static OrderItemFinalizationWorker Worker(AppHarness app, AsyncServiceScope scope) =>
        new(scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new AfterSalesWindowOptions()),
            NullLogger<OrderItemFinalizationWorker>.Instance);

    private static async Task ShiftDeadlinesAsync(AppHarness app, int orderId, TimeSpan shift)
    {
        await using var db = app.CreateDbContext();
        foreach (var item in await db.OrderItems.Where(x => x.OrderID == orderId && x.AfterSalesDeadline != null).ToListAsync())
            item.AfterSalesDeadline = item.AfterSalesDeadline!.Value + shift;
        await db.SaveChangesAsync();
    }

    private static async Task<(OrderFulfillmentStatus Status, List<OrderItemReceiptStatus> Items)> StateAsync(AppHarness app, int orderId)
    {
        await using var db = app.CreateDbContext();
        var order = await db.Orders.AsNoTracking().SingleAsync(x => x.Id == orderId);
        var items = await db.OrderItems.AsNoTracking().Where(x => x.OrderID == orderId).Select(x => x.ReceiptStatus).ToListAsync();
        return (order.OrderFulfillmentStatus, items);
    }

    [Fact]
    public async Task Delivered_orders_complete_by_themselves_once_the_after_sale_window_has_passed()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        await using var scope = app.CreateScope();
        var worker = Worker(app, scope);

        // Còn trong hạn: không làm gì
        await worker.RunOnceAsync(default);
        Assert.Equal(OrderFulfillmentStatus.Delivered, (await StateAsync(app, orderId)).Status);
        Assert.DoesNotContain(orderId, await app.RunAsync(sp => sp.GetRequiredService<IOrderItemLifecycleService>().GetDueOrderIdsAsync()));

        // Hết hạn
        await ShiftDeadlinesAsync(app, orderId, TimeSpan.FromDays(-30));
        Assert.Contains(orderId, await app.RunAsync(sp => sp.GetRequiredService<IOrderItemLifecycleService>().GetDueOrderIdsAsync()));
        Assert.True(await worker.RunOnceAsync(default) >= 1);

        var (status, items) = await StateAsync(app, orderId);
        Assert.Equal(OrderFulfillmentStatus.Completed, status);
        Assert.All(items, x => Assert.Equal(OrderItemReceiptStatus.AutoConfirmed, x));

        // Lượt sau: không đổi gì nữa
        await worker.RunOnceAsync(default);
        Assert.Equal(OrderFulfillmentStatus.Completed, (await StateAsync(app, orderId)).Status);
    }

    [Fact]
    public async Task Customer_confirms_single_items_of_their_own_order_only()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        List<int> itemIds;
        await using (var db = app.CreateDbContext())
            itemIds = await db.OrderItems.AsNoTracking().Where(x => x.OrderID == orderId).Select(x => x.Id).ToListAsync();
        var lifecycle = (IServiceProvider sp) => sp.GetRequiredService<IOrderItemLifecycleService>();

        app.ActAs(2, "Customer");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => lifecycle(sp).ConfirmReceiptAsync(orderId, itemIds[0])));

        app.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => lifecycle(sp).ConfirmReceiptAsync(orderId, 999_999)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => lifecycle(sp).ConfirmReceiptAsync(999_999, itemIds[0])));

        foreach (var id in itemIds)
            await app.RunAsync(sp => lifecycle(sp).ConfirmReceiptAsync(orderId, id));
        // Xác nhận lại: không lỗi, không đổi
        await app.RunAsync(sp => lifecycle(sp).ConfirmReceiptAsync(orderId, itemIds[0]));

        var (status, items) = await StateAsync(app, orderId);
        Assert.Equal(OrderFulfillmentStatus.Completed, status);
        Assert.All(items, x => Assert.Equal(OrderItemReceiptStatus.Confirmed, x));
    }
}
