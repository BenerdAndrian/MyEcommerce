using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// E (consistency audit s12): các thao tác tranh chấp cùng dữ liệu không được làm 2 lần hay để trạng thái mâu thuẫn.
// SQLite không mô phỏng được khóa đồng thời thật; test dựng lại đúng thứ tự xen kẽ bằng entity cũ (stale) ở scope
// khác. Trên SQL Server, LockOrderForUpdateAsync + điều kiện claim theo cột của chính dòng xếp hàng các bên.
public class ConsistencyGuardTests
{
    private static async Task<es.Stock> StockAsync(AppHarness app, int variantId, int warehouseId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<es.Stock>().AsNoTracking().SingleAsync(x => x.ProductVariantID == variantId && x.WarehouseID == warehouseId);
    }

    private static async Task<Dictionary<int, int>> ReservedAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<es.Stock>().AsNoTracking().Where(x => x.WarehouseID == 1).ToDictionaryAsync(x => x.ProductVariantID, x => x.ReservedQuantity);
    }

    [Fact]
    public async Task Label_cannot_be_claimed_for_a_cancelled_order()
    {
        var r = await LabelPurchaseIdempotencyTests.ReadyForLabelAsync();
        await using var _ = r.App;

        // Khách hủy (chưa có label → hủy ngay)
        r.App.ActAs(3, "Customer");
        await r.App.RunAsync(sp => sp.GetRequiredService<ICancelRequestService>()
            .CancelOrderRequestAsync(r.OrderId, new CancelOrderRequestDto { Content = "đổi ý" }));

        // Lượt mua label đã load shipment trước khi hủy, giờ mới claim: phải bị từ chối
        var claimed = await r.App.RunAsync(sp => sp.GetRequiredService<IPackingRepository>().TryClaimLabelPurchaseAsync(r.ShipmentId, default));
        Assert.False(claimed);
        Assert.Empty(r.App.Carrier.BuyRequests);
    }

    [Fact]
    public async Task Cancelling_with_a_stale_order_while_a_label_purchase_was_just_claimed_is_refused()
    {
        var r = await LabelPurchaseIdempotencyTests.ReadyForLabelAsync();
        await using var _ = r.App;
        var reservedBefore = await ReservedAsync(r.App);

        await using var scope = r.App.CreateScope();
        var sp = scope.ServiceProvider;

        // Lệnh hủy đã load đơn (chưa có label) ...
        var staleOrder = (await sp.GetRequiredService<IOrderRepository>().GetWithFulfillmentAsync(r.OrderId))!;

        // ... thì kho claim mua label ở request khác
        Assert.True(await r.App.RunAsync(other => other.GetRequiredService<IPackingRepository>().TryClaimLabelPurchaseAsync(r.ShipmentId, default)));

        var unitOfWork = sp.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginTransactionAsync();
        await Assert.ThrowsAsync<BadRequestException>(() => sp.GetRequiredService<IOrderService>().DeleteOrderByOrderEntityAsync(staleOrder));
        await unitOfWork.RollbackTransactionAsync();

        Assert.Equal(reservedBefore, await ReservedAsync(r.App));
        await using var db = r.App.CreateDbContext();
        Assert.NotEqual(OrderFulfillmentStatus.Cancelled, (await db.Orders.AsNoTracking().SingleAsync(x => x.Id == r.OrderId)).OrderFulfillmentStatus);
    }

    [Fact]
    public async Task A_second_cancellation_with_a_stale_order_does_not_release_stock_twice()
    {
        var r = await LabelPurchaseIdempotencyTests.ReadyForLabelAsync();
        await using var _ = r.App;
        var reservedBefore = await ReservedAsync(r.App);

        await using var scope = r.App.CreateScope();
        var sp = scope.ServiceProvider;
        var staleOrder = (await sp.GetRequiredService<IOrderRepository>().GetWithFulfillmentAsync(r.OrderId))!;

        // Bên kia hủy trước và commit (trả tồn 1 lần + 1 nghĩa vụ hoàn tiền)
        r.App.ActAs(3, "Customer");
        await r.App.RunAsync(other => other.GetRequiredService<ICancelRequestService>()
            .CancelOrderRequestAsync(r.OrderId, new CancelOrderRequestDto { Content = "đổi ý" }));
        var reservedAfterFirst = await ReservedAsync(r.App);
        Assert.NotEqual(reservedBefore, reservedAfterFirst);

        var unitOfWork = sp.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginTransactionAsync();
        await Assert.ThrowsAsync<ConflictException>(() => sp.GetRequiredService<IOrderService>().DeleteOrderByOrderEntityAsync(staleOrder));
        await unitOfWork.RollbackTransactionAsync();

        Assert.Equal(reservedAfterFirst, await ReservedAsync(r.App));
        await using var db = r.App.CreateDbContext();
        Assert.Single(await db.PaymentRefunds.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Selling_more_than_is_reserved_is_refused_and_leaves_stock_untouched()
    {
        var app = new AppHarness();
        await using var _ = app;
        var before = await StockAsync(app, 1, 1);

        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(async sp =>
        {
            await sp.GetRequiredService<IInventoryService>().SaleStockAsync(new SaleInventoryDto
            {
                ProductVariantID = 1,
                WarehouseID = 1,
                SaleProductQuantity = before.ReservedQuantity + 1
            });
            await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        }));

        var after = await StockAsync(app, 1, 1);
        Assert.Equal(before.OnHand, after.OnHand);
        Assert.Equal(before.ReservedQuantity, after.ReservedQuantity);
    }

    [Fact]
    public async Task Stock_has_one_row_per_variant_and_warehouse()
    {
        var app = new AppHarness();
        await using var _ = app;

        await using var db = app.CreateDbContext();
        db.Set<es.Stock>().Add(new es.Stock { ProductVariantID = 1, WarehouseID = 1, OnHand = 5 });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Inspection_decided_elsewhere_cannot_be_overwritten_by_a_stale_request()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;

        int orderItemId;
        await using (var db = app.CreateDbContext())
            orderItemId = (await db.OrderItems.AsNoTracking().SingleAsync(x => x.OrderID == orderId && x.ProductVariantID == 1)).Id;

        app.ActAs(3, "Customer");
        var request = await app.RunAsync(sp => sp.GetRequiredService<IAfterSalesService>().CreateReturnRequestAsync(new ReturnRequestModel
        {
            OrderId = orderId,
            OrderItemId = orderItemId,
            ProductVariantId = 1,
            Quantity = 1,
            Reason = ReturnReason.SpoiledProduct,
            PickUpAddressId = 1,
            ImageFiles = []
        }, default));
        await app.ActAsAdminOperatorAsync(1);
        await app.RunAsync(sp => sp.GetRequiredService<IAfterSalesService>().ApproveAfterSalesRequestAsync(request.AfterSaleId, default));
        await app.RunAsync(sp => sp.GetRequiredService<IAfterSaleLogisticsService>().PrepareReturnShipmentAsync(request.AfterSaleId, default));
        await app.RunAsync(sp => sp.GetRequiredService<IAfterSaleLogisticsService>().ReceiveReturnAsync(request.AfterSaleId, "đã nhận", default));

        // Request B đã đọc yêu cầu (Pending) trước khi request A duyệt xong
        await using var stale = app.CreateDbContext();
        var staleAfterSale = await stale.Set<AfterSales>().SingleAsync(x => x.Id == request.AfterSaleId);

        await app.RunAsync(sp => sp.GetRequiredService<IAfterSalesService>().ApproveInspection(request.AfterSaleId, "đạt"));

        staleAfterSale.InspectionStatus = InspectionStatus.Rejected;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => stale.SaveChangesAsync());

        await using var check = app.CreateDbContext();
        Assert.Equal(InspectionStatus.Approved, (await check.Set<AfterSales>().AsNoTracking().SingleAsync(x => x.Id == request.AfterSaleId)).InspectionStatus);
        Assert.Single(await check.PaymentRefunds.AsNoTracking().Where(x => x.AfterSaleId == request.AfterSaleId).ToListAsync());
    }
}
