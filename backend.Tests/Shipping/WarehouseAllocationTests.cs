using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Shipping;

// Phân bổ kho (coverage s15f: nhánh tách nhiều kho 0 %): 1 kho đủ hàng → phương án 1 kho; không kho nào đủ → ghép nhóm kho
// (ít kho nhất trước, tối đa 3 rồi 5 kiện tách), không bao giờ kho "thừa" trong nhóm; tồn đang giữ (StockCredit) được tính.
public class WarehouseAllocationTests
{
    private static IWarehouseAllocationService Allocation(IServiceProvider sp) => sp.GetRequiredService<IWarehouseAllocationService>();

    private static async Task SetStockAsync(AppHarness app, params (int Variant, int Warehouse, int OnHand, int Reserved)[] stocks)
    {
        await using var db = app.CreateDbContext();
        // Chỉ kho có phương thức vận chuyển dùng được mới được phân bổ (s15v): kho 1, 2 có cấu hình như fixture chung
        if (!await db.Set<WarehouseShippingMethod>().AnyAsync())
            await TestFixtures.AddShippingConfigAsync(db, ShippingFixture.WarehouseShippingMethods);
        var variants = stocks.Select(x => x.Variant).Distinct().ToList();
        await db.Set<es.Stock>().Where(x => variants.Contains(x.ProductVariantID)).ExecuteDeleteAsync();
        foreach (var s in stocks)
            db.Add(new es.Stock { ProductVariantID = s.Variant, WarehouseID = s.Warehouse, OnHand = s.OnHand, ReservedQuantity = s.Reserved, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
    }

    private static List<OrderItemDto> Items(params (int Variant, int Quantity)[] items) =>
        items.Select(x => new OrderItemDto { ProductVariantId = x.Variant, Quantity = x.Quantity }).ToList();

    private static string Describe(List<FullFillWarehouse> plan) =>
        string.Join(" | ", plan.OrderBy(x => x.Warehouse.WarehouseID).Select(w =>
            $"{w.Warehouse.WarehouseID}:" + string.Join(",", w.OrderItemAvailables.OrderBy(i => i.productVariantId).Select(i => $"{i.productVariantId}x{i.Quantity}"))));

    [Fact]
    public async Task One_warehouse_with_everything_wins_over_splitting()
    {
        await using var app = new AppHarness();
        await SetStockAsync(app, (1, 1, 5, 0), (2, 1, 5, 0), (1, 2, 5, 0));

        var plans = await app.RunAsync(sp => Allocation(sp).GenerateFullfillmentPlanAsync(Items((1, 2), (2, 1))));
        var plan = Assert.Single(plans);
        Assert.Equal("1:1x2,2x1", Describe(plan));
    }

    [Fact]
    public async Task Order_is_split_across_warehouses_when_none_has_everything()
    {
        await using var app = new AppHarness();
        // Variant 1 chỉ ở kho 1, variant 2 chỉ ở kho 2
        await SetStockAsync(app, (1, 1, 5, 0), (2, 2, 5, 0));
        var plans = await app.RunAsync(sp => Allocation(sp).GenerateFullfillmentPlanAsync(Items((1, 2), (2, 3))));
        Assert.Equal("1:1x2 | 2:2x3", Describe(Assert.Single(plans)));

        // Một variant thiếu ở mọi kho riêng lẻ: 3 ở kho 1 + 2 ở kho 2 (giữ chỗ 1) → cần 4 = 3 + 1
        await SetStockAsync(app, (1, 1, 3, 0), (1, 2, 3, 1));
        var split = Assert.Single(await app.RunAsync(sp => Allocation(sp).GenerateFullfillmentPlanAsync(Items((1, 4)))));
        Assert.Equal(4, split.SelectMany(x => x.OrderItemAvailables).Sum(x => x.Quantity));
        Assert.Equal(2, split.Count);
        Assert.All(split, w => Assert.True(w.OrderItemAvailables.Sum(x => x.Quantity) > 0));   // không có kho rỗng trong nhóm
    }

    [Fact]
    public async Task Not_enough_stock_anywhere_is_refused_and_held_stock_counts_back()
    {
        await using var app = new AppHarness();
        await SetStockAsync(app, (1, 1, 2, 0), (1, 2, 1, 0));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Allocation(sp).GenerateFullfillmentPlanAsync(Items((1, 4)))));
        await SetStockAsync(app, (1, 1, 0, 0));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Allocation(sp).GenerateFullfillmentPlanAsync(Items((1, 1)))));

        // Đổi địa chỉ đơn đã giữ 2 đơn vị ở kho 1: phần đó được cộng lại khi lập lại kế hoạch (StockCredit)
        await SetStockAsync(app, (1, 1, 2, 2));
        var credit = new StockCredit([(1, 1, 2)]);
        var plan = Assert.Single(await app.RunAsync(sp => Allocation(sp).GenerateFullfillmentPlanAsync(Items((1, 2)), credit)));
        Assert.Equal("1:1x2", Describe(plan));
    }

    [Fact]
    public void Split_candidates_prefer_few_shipments()
    {
        static List<FullFillWarehouse> Plan(int warehouses) =>
            Enumerable.Range(1, warehouses).Select(i => new FullFillWarehouse { Warehouse = new WarehouseResponseDto { WarehouseID = i } }).ToList();

        var preferred = WarehouseAllocationAlgorithm.GetShipmentSplitCandidates([Plan(2), Plan(4), Plan(6)], preferredShipmentSplits: 3, maximumShipmentSplits: 5);
        Assert.Equal([2], preferred.Select(x => x.Count));
        var fallback = WarehouseAllocationAlgorithm.GetShipmentSplitCandidates([Plan(4), Plan(6)], 3, 5);
        Assert.Equal([4], fallback.Select(x => x.Count));
        Assert.Equal([6], WarehouseAllocationAlgorithm.GetShipmentSplitCandidates([Plan(6)], 3, 5).Select(x => x.Count));
    }
}
