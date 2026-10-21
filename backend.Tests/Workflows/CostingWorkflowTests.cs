using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Giá vốn bình quân gia quyền liên hoàn (P2, user duyệt 2026-10-21): tính lại ở mỗi lần nhập có giá (tay, tồn đầu, PO
// gồm phân bổ chi phí khác), xuất bán ghi giá bình quân + mã đơn, hàng trả nhập lại đúng giá đã xuất, báo cáo lợi nhuận gộp.
public class CostingWorkflowTests
{
    private static IInventoryService Inventory(IServiceProvider sp) => sp.GetRequiredService<IInventoryService>();

    private static async Task<decimal?> AverageAsync(AppHarness app, int variantId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<VariantCost>().Where(x => x.ProductVariantId == variantId).Select(x => (decimal?)x.AverageCost).SingleOrDefaultAsync();
    }

    private static async Task<InventoryTransaction> LastTransactionAsync(AppHarness app, int variantId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<InventoryTransaction>().AsNoTracking().Where(x => x.Stock.ProductVariantID == variantId).OrderByDescending(x => x.Id).FirstAsync();
    }

    [Fact]
    public void Average_and_landed_cost_rules()
    {
        Assert.Equal(100m, InventoryCostRules.NewAverage(0, null, 10, 100m));
        Assert.Equal(150m, InventoryCostRules.NewAverage(10, 100m, 10, 200m));
        Assert.Equal(120m, InventoryCostRules.NewAverage(20, 150m, 5, 0m));       // hàng được tặng giá 0 kéo bình quân xuống
        Assert.Equal(80m, InventoryCostRules.NewAverage(5, null, 2, 80m));        // có tồn nhưng chưa có giá → giá nhập
        Assert.Equal(33.3333m, InventoryCostRules.NewAverage(2, 50m, 1, 0m));     // 4 chữ số lẻ
        Assert.Equal(150m, InventoryCostRules.AverageOf([(1, 100m), (1, 200m), (3, null)]));
        Assert.Null(InventoryCostRules.AverageOf([(2, null)]));

        var po = new PurchaseOrder { OtherCosts = 50_000 };
        po.Lines.Add(new PurchaseOrderLine { OrderedQty = 10, LineTotal = 1_000_000 });
        po.Lines.Add(new PurchaseOrderLine { OrderedQty = 4, LineTotal = 1_000_000 });
        // (1.000.000 + 25.000 phân bổ) / 10
        Assert.Equal(102_500m, PurchaseOrderRules.LandedUnitCost(po, po.Lines[0]));
        Assert.Equal(256_250m, PurchaseOrderRules.LandedUnitCost(po, po.Lines[1]));
    }

    [Fact]
    public async Task Manual_and_opening_receipts_move_the_perpetual_average()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        var product = await app.RunAsync(sp => sp.GetRequiredService<IProductService>().CreateProduct(new CreateProductDto
            { ProductName = "Giá vốn", Description = "d", CategoryID = 1, Price = 300, InitialStocks = [new() { WarehouseId = 1, Quantity = 10, UnitCost = 100 }] }));
        var variantId = product.DefaultVariantId!.Value;
        Assert.Equal(100m, await AverageAsync(app, variantId));
        Assert.Equal(InventorySourceType.OpeningBalance, (await LastTransactionAsync(app, variantId)).SourceType);

        await app.RunAsync(sp => Inventory(sp).ReceiveStockAsync(new ReceiveInventoryDto { ProductVariantID = variantId, WarehouseID = 2, ReceivedProductQuantity = 10, UnitCost = 200 }));
        Assert.Equal(150m, await AverageAsync(app, variantId));   // tồn của mọi kho

        await app.RunAsync(sp => Inventory(sp).ReceiveStockAsync(new ReceiveInventoryDto
            { ProductVariantID = variantId, WarehouseID = 1, ReceivedProductQuantity = 5, UnitCost = 0, SourceType = InventorySourceType.Gift, Note = "Được tặng" }));
        Assert.Equal(120m, await AverageAsync(app, variantId));

        // Không có giá: giữ bình quân, sổ ghi giá bình quân hiện tại
        await app.RunAsync(sp => Inventory(sp).ReceiveStockAsync(new ReceiveInventoryDto { ProductVariantID = variantId, WarehouseID = 1, ReceivedProductQuantity = 1 }));
        Assert.Equal(120m, await AverageAsync(app, variantId));
        Assert.Equal(120m, (await LastTransactionAsync(app, variantId)).UnitCost);

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => sp.GetRequiredService<IProductService>().CreateProduct(new CreateProductDto
            { ProductName = "Giá âm", Description = "d", CategoryID = 1, Price = 1, InitialStocks = [new() { WarehouseId = 1, Quantity = 1, UnitCost = -1 }] })));
    }

    [Fact]
    public async Task Po_receipts_use_the_landed_unit_cost()
    {
        await using var app = new AppHarness();
        app.ActAs(1, "Admin");
        var partner = await app.RunAsync(sp => sp.GetRequiredService<IPartnerService>().CreateAsync(new PartnerUpsertDto { Code = "COST", Name = "NCC", PartnerType = PartnerType.Supplier }));
        var orders = (IServiceProvider sp) => sp.GetRequiredService<IPurchaseOrderService>();
        var po = await app.RunAsync(sp => orders(sp).CreateAsync(new PurchaseOrderUpsertDto
        {
            PartnerId = partner.PartnerId, WarehouseId = 1, OtherCosts = 50_000,
            Lines = [new() { ProductVariantId = 1, OrderedQty = 10, UnitPrice = 100_000, TaxRate = 10 }, new() { ProductVariantId = 3, OrderedQty = 4, UnitPrice = 250_000 }]
        }));
        await app.RunAsync(sp => orders(sp).IssueAsync(po.PurchaseOrderId));
        var line1 = po.Lines.Single(x => x.ProductVariantId == 1).LineId;

        Assert.Null(await AverageAsync(app, 1));   // seed chưa có giá vốn
        await app.RunAsync(sp => orders(sp).CreateReceiptAsync(po.PurchaseOrderId,
            new CreateGoodsReceiptDto { Lines = [new() { PurchaseOrderLineId = line1, DeliveredQty = 4 }] }));

        var tx = await LastTransactionAsync(app, 1);
        Assert.Equal((InventorySourceType.PurchaseOrder, 102_500m), (tx.SourceType, tx.UnitCost!.Value));   // không gồm VAT
        Assert.Equal(102_500m, await AverageAsync(app, 1));
    }

    [Fact]
    public async Task Sales_record_cost_per_order_returns_come_back_at_that_cost_and_profit_is_reported()
    {
        var ready = await LabelPurchaseIdempotencyTests.ReadyForLabelAsync();
        await using var app = ready.App;
        var packing = (IServiceProvider sp) => sp.GetRequiredService<IPackingService>();

        // Variant 1 có giá vốn 1.000.000 (nhập 1 đơn vị có giá), variant 5 chưa có giá vốn
        app.ActAs(1, "Admin");
        await app.RunAsync(sp => Inventory(sp).ReceiveStockAsync(new ReceiveInventoryDto { ProductVariantID = 1, WarehouseID = 1, ReceivedProductQuantity = 1, UnitCost = 1_000_000 }));
        Assert.Equal(1_000_000m, await AverageAsync(app, 1));

        await app.ActAsAdminOperatorAsync(1);
        await app.RunAsync(sp => packing(sp).BuyLabelAsync(ready.ShipmentId, ready.RateId, default));
        string trackingCode;
        await using (var db = app.CreateDbContext())
            trackingCode = (await db.Set<OrderWarehouseShipmentParcelProvider>().SingleAsync()).TrackingNumber!;
        Assert.True(await app.RunAsync(sp => sp.GetRequiredService<IShipmentTrackingService>().ApplyCarrierTrackingUpdateAsync(
            new CarrierTrackingUpdate { TrackingCode = trackingCode, Status = ShipmentStatus.InTransit, OccurredAt = DateTime.UtcNow }, default)));

        await using (var db = app.CreateDbContext())
        {
            var sales = await db.Set<InventoryTransaction>().AsNoTracking().Include(x => x.Stock)
                .Where(x => x.Type == InventoryTransactionType.Sale).ToListAsync();
            Assert.All(sales, x => Assert.Equal(ready.OrderId, x.OrderID));
            Assert.Equal(1_000_000m, sales.Single(x => x.Stock.ProductVariantID == 1).UnitCost);
            Assert.Null(sales.Single(x => x.Stock.ProductVariantID == 5).UnitCost);
        }

        app.ActAs(1, "Admin");
        var statistics = (IServiceProvider sp) => sp.GetRequiredService<IStatisticsService>();
        var profit = await app.RunAsync(sp => statistics(sp).GetProfitAsync(new StatisticsQueryDto()));
        Assert.Equal((3, 1), (profit.UnitsSold, profit.UnitsSoldWithoutCost));   // 2 × variant 1 + 1 × variant 5
        Assert.Equal(2_000_000m, profit.CostOfGoodsSold);
        Assert.Equal(profit.NetRevenue - 2_000_000m, profit.GrossProfit);
        Assert.True(profit.NetRevenue > 0);
        Assert.NotNull(profit.GrossMarginPercent);
        Assert.True(profit.InventoryValue > 0);
        Assert.True(profit.UnitsInStockWithoutCost > 0);   // variant seed khác chưa có giá vốn

        // Hàng trả (đạt, nhập lại) về đúng giá đã xuất → giá vốn hàng bán giảm đúng 1.000.000
        await app.RunAsync(async sp =>
        {
            var uow = sp.GetRequiredService<IUnitOfWork>();
            await uow.BeginTransactionAsync();
            await Inventory(sp).RestockReturnedAsync(1, 1, 1, "Hàng trả test", ready.OrderId);
            await uow.SaveChangesAsync();
            await uow.CommitTransactionAsync();
        });
        var restock = await LastTransactionAsync(app, 1);
        Assert.Equal((InventorySourceType.Return, 1_000_000m, (int?)ready.OrderId), (restock.SourceType, restock.UnitCost!.Value, restock.OrderID));
        var after = await app.RunAsync(sp => statistics(sp).GetProfitAsync(new StatisticsQueryDto()));
        Assert.Equal((1_000_000m, 1), (after.CostOfGoodsSold, after.UnitsReturnedToStock));
    }
}
