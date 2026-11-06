using backend.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Inventory;

// 2026-11-05 (user): màn tồn kho không biết dòng nào là phiên bản nào, bấm vào lại sang trang sản phẩm.
// Dòng tồn mang tên phiên bản theo giá trị tùy chọn; trang chi tiết tồn đọc dòng tồn + lịch sử nhập / xuất của nó.
public class StockDetailTests
{
    private const int AdminId = 1;
    private const int StaffId = 2;
    private const int Variant = 1;   // seed: iPhone 15 Đen 128GB, kho 1

    private static IInventoryService Inventory(IServiceProvider sp) => sp.GetRequiredService<IInventoryService>();

    [Fact]
    public async Task Stock_rows_name_the_variant_and_the_detail_lists_its_movements_newest_first()
    {
        await using var app = new AppHarness();
        app.ActAs(AdminId, "Admin");

        var row = (await app.RunAsync(sp => Inventory(sp).GetByWarehouseIdAsync(1))).Single(x => x.ProductVariantID == Variant);
        Assert.Equal("Đen · 128GB", row.VariantLabel);

        await app.RunAsync(sp => Inventory(sp).ReceiveStockAsync(new ReceiveInventoryDto
        {
            ProductVariantID = Variant, WarehouseID = 1, ReceivedProductQuantity = 5, SourceType = InventorySourceType.Other, Note = "Nhập thử"
        }));
        await app.RunAsync(sp => Inventory(sp).AdjustStockAsync(new AdjustInventoryDto
        {
            ProductVariantID = Variant, WarehouseID = 1, AdjustProductQuantity = -2, Reason = "Hỏng khi kiểm"
        }));

        var detail = await app.RunAsync(sp => Inventory(sp).GetByIdAsync(row.StockID));
        Assert.Equal((row.ProductName, "Đen · 128GB", "Kho Hồ Chí Minh"), (detail.ProductName, detail.VariantLabel, detail.WarehouseName));
        Assert.Equal(row.OnHand + 3, detail.OnHand);

        var movements = await app.RunAsync(sp => Inventory(sp).GetMovementsAsync(row.StockID, 50));
        Assert.Equal([InventoryTransactionType.Adjust, InventoryTransactionType.Received], movements.Take(2).Select(x => x.Type));
        Assert.Equal("Hỏng khi kiểm", movements[0].Reason);
        Assert.Single(await app.RunAsync(sp => Inventory(sp).GetMovementsAsync(row.StockID, 1)));

        // Cùng phiên bản ở mọi kho (trang chi tiết hiện "các kho khác")
        var everywhere = await app.RunAsync(sp => Inventory(sp).GetByProductVariantIdAsync(Variant));
        Assert.All(everywhere, x => Assert.Equal("Đen · 128GB", x.VariantLabel));
    }

    [Fact]
    public async Task Warehouse_staff_only_see_movements_of_their_own_warehouse()
    {
        await using var app = new AppHarness();
        app.ActAs(AdminId, "Admin");
        var stockId = (await app.RunAsync(sp => Inventory(sp).GetByWarehouseIdAsync(1))).First().StockID;
        await using (var db = app.CreateDbContext())
        {
            db.Add(new UserWarehouse { UserId = StaffId, WarehouseId = 2, CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        app.ActAs(StaffId, "Warehouse");

        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Inventory(sp).GetMovementsAsync(stockId, 50)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Inventory(sp).GetMovementsAsync(999_999, 50)));
    }

    [Fact]
    public void Variant_label_orders_values_by_option_and_is_null_without_options()
    {
        Assert.Equal("Hải sản · Cấp 1", VariantLabelRules.Label([(1, "Cấp 1"), (0, "Hải sản")]));
        Assert.Null(VariantLabelRules.Label([]));
    }
}
