using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Tồn kho (s15c coverage): nhập hàng (dòng tồn có sẵn / dòng mới), điều chỉnh không xuống dưới phần đang giữ, giữ /
// trả giữ chỗ không vượt giới hạn, mỗi thao tác ghi InventoryTransaction. Seed: variant 1 @ kho 1 = 50 on hand / 5 giữ.
public class InventoryWorkflowTests
{
    private static IInventoryService Inventory(IServiceProvider sp) => sp.GetRequiredService<IInventoryService>();

    private static async Task<es.Stock> StockAsync(AppHarness app, int variantId, int warehouseId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<es.Stock>().AsNoTracking().SingleAsync(x => x.ProductVariantID == variantId && x.WarehouseID == warehouseId);
    }

    [Fact]
    public async Task Receiving_adds_to_an_existing_row_or_creates_one_with_the_received_quantity()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        var before = await StockAsync(app, 1, 1);

        await app.RunAsync(sp => Inventory(sp).ReceiveStockAsync(new ReceiveInventoryDto { ProductVariantID = 1, WarehouseID = 1, ReceivedProductQuantity = 10 }));
        Assert.Equal(before.OnHand + 10, (await StockAsync(app, 1, 1)).OnHand);

        // Variant 1 chưa có ở kho 2: tạo dòng tồn mới đúng số lượng nhập, chưa giữ chỗ
        await using (var db = app.CreateDbContext())
            Assert.False(await db.Set<es.Stock>().AnyAsync(x => x.ProductVariantID == 1 && x.WarehouseID == 2));
        await app.RunAsync(sp => Inventory(sp).ReceiveStockAsync(new ReceiveInventoryDto { ProductVariantID = 1, WarehouseID = 2, ReceivedProductQuantity = 7 }));
        var created = await StockAsync(app, 1, 2);
        Assert.Equal((7, 0), (created.OnHand, created.ReservedQuantity));

        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Inventory(sp).ReceiveStockAsync(new ReceiveInventoryDto { ProductVariantID = 999_999, WarehouseID = 1, ReceivedProductQuantity = 1 })));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Inventory(sp).ReceiveStockAsync(new ReceiveInventoryDto { ProductVariantID = 1, WarehouseID = 999_999, ReceivedProductQuantity = 1 })));

        await using (var db = app.CreateDbContext())
            Assert.Equal(2, await db.Set<InventoryTransaction>().CountAsync(x => x.Type == InventoryTransactionType.Received));
    }

    [Fact]
    public async Task Adjusting_never_goes_below_what_orders_hold()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        var before = await StockAsync(app, 1, 1);

        // Xuống đúng bằng phần đang giữ được; thấp hơn 1 → 400, tồn giữ nguyên
        await app.RunAsync(sp => Inventory(sp).AdjustStockAsync(new AdjustInventoryDto { ProductVariantID = 1, WarehouseID = 1, AdjustProductQuantity = before.ReservedQuantity - before.OnHand, Reason = "kiểm kê" }));
        Assert.Equal(before.ReservedQuantity, (await StockAsync(app, 1, 1)).OnHand);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Inventory(sp).AdjustStockAsync(new AdjustInventoryDto { ProductVariantID = 1, WarehouseID = 1, AdjustProductQuantity = -1, Reason = "hỏng" })));
        Assert.Equal(before.ReservedQuantity, (await StockAsync(app, 1, 1)).OnHand);

        // Không có dòng tồn ở kho đó: 404 (điều chỉnh không tạo tồn, phải nhập hàng)
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Inventory(sp).AdjustStockAsync(new AdjustInventoryDto { ProductVariantID = 1, WarehouseID = 2, AdjustProductQuantity = 5, Reason = "x" })));
    }

    [Fact]
    public async Task Reserve_and_release_stay_within_available_and_reserved()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        var before = await StockAsync(app, 1, 1);

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Inventory(sp).ReserveStockAsync(new ReserveInventoryDto { ProductVariantID = 1, WarehouseID = 1, ReservedProductQuantity = before.Available + 1 })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Inventory(sp).ReleaseStockAsync(new ReleaseInventoryDto { ProductVariantID = 1, WarehouseID = 1, ReleasedProductQuantity = before.ReservedQuantity + 1 })));

        await app.RunAsync(async sp =>
        {
            await Inventory(sp).ReserveStockAsync(new ReserveInventoryDto { ProductVariantID = 1, WarehouseID = 1, ReservedProductQuantity = 2 });
            await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        });
        Assert.Equal(before.ReservedQuantity + 2, (await StockAsync(app, 1, 1)).ReservedQuantity);

        Assert.Equal(before.Available - 2 + (await TotalOtherWarehousesAsync(app)), await app.RunAsync(sp => Inventory(sp).GetTotalAvailableQuantityFromAllWarehousesAsync(1)));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Inventory(sp).RestockReturnedAsync(1, 1, 0, "trả hàng")));
    }

    private static async Task<int> TotalOtherWarehousesAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<es.Stock>().Where(x => x.ProductVariantID == 1 && x.WarehouseID != 1).SumAsync(x => x.OnHand - x.ReservedQuantity);
    }

    private static async Task<int> SoldAsync(AppHarness app, int variantId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<ProductVariants>().AsNoTracking().Where(x => x.Id == variantId).Select(x => x.SoldQuantity).SingleAsync();
    }

    // Số đã bán (s15d): đổi thẳng trong DB nên chỉ chạy trong transaction của nghiệp vụ (rollback cùng tồn kho), sàn 0
    [Fact]
    public async Task Sold_quantity_changes_only_inside_the_business_transaction_and_never_goes_below_zero()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        var sold = await SoldAsync(app, 1);

        await Assert.ThrowsAsync<InvalidOperationException>(() => app.RunAsync(sp => Inventory(sp).RestockReturnedAsync(1, 1, 1, "test")));
        Assert.Equal(sold, await SoldAsync(app, 1));

        // Rollback → số đã bán không đổi
        await app.RunAsync(async sp =>
        {
            var uow = sp.GetRequiredService<IUnitOfWork>();
            await uow.BeginTransactionAsync();
            await Inventory(sp).RestockReturnedAsync(1, 1, 1, "test");
            await uow.RollbackTransactionAsync();
        });
        Assert.Equal(sold, await SoldAsync(app, 1));

        // Nhập lại nhiều hơn số đã bán → 0, không âm
        await app.RunAsync(async sp =>
        {
            var uow = sp.GetRequiredService<IUnitOfWork>();
            await uow.BeginTransactionAsync();
            await Inventory(sp).RestockReturnedAsync(1, 1, sold + 5, "test");
            await uow.SaveChangesAsync();
            await uow.CommitTransactionAsync();
        });
        Assert.Equal(0, await SoldAsync(app, 1));
    }
}
