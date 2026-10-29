using backend.Tests.Infrastructure;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// KS1 (b) (design/refund-payouts.md §5): hàng khắc sẵn là biến thể có tồn riêng; khắc trước một lô = chuyển đổi tồn một bước tại một kho —
// nguồn −N (chỉ phần còn trống), đích +N, giá vốn đích = giá nguồn + công làm thêm (bình quân liên hoàn), sổ kho ghi cả hai chiều.
public class StockConversionTests
{
    private const int AdminId = 1;
    private const int WarehouseId = 1;
    private const int Blank = 5;      // hàng trơn
    private const int Engraved = 4;   // hàng "đã khắc sẵn tên X" (biến thể riêng)

    private static IStockConversionService Conversions(IServiceProvider sp) => sp.GetRequiredService<IStockConversionService>();

    private static async Task<(int OnHand, int Reserved)> StockAsync(AppHarness app, int variantId)
    {
        await using var db = app.CreateDbContext();
        var s = await db.Stocks.AsNoTracking().SingleOrDefaultAsync(x => x.WarehouseID == WarehouseId && x.ProductVariantID == variantId);
        return (s?.OnHand ?? 0, s?.ReservedQuantity ?? 0);
    }

    private static StockConversionCreateDto Dto(int quantity, string? reason = "Khắc sẵn tên Minh", decimal? extra = 20_000m) => new()
    {
        WarehouseId = WarehouseId, FromVariantId = Blank, ToVariantId = Engraved, Quantity = quantity, ExtraUnitCost = extra, Reason = reason
    };

    [Fact]
    public async Task Converting_blanks_into_engraved_items_moves_free_stock_and_carries_the_cost_plus_the_work()
    {
        await using var app = new AppHarness();
        int existingAll;
        decimal? engravedAverage;
        await using (var db = app.CreateDbContext())
        {
            var cost = await db.Set<VariantCost>().SingleOrDefaultAsync(x => x.ProductVariantId == Blank);
            if (cost == null)
                db.Add(new VariantCost { ProductVariantId = Blank, AverageCost = 100_000m, UpdatedAt = DateTime.UtcNow });
            else
                cost.AverageCost = 100_000m;
            await db.SaveChangesAsync();
            existingAll = await db.Stocks.Where(x => x.ProductVariantID == Engraved).SumAsync(x => x.OnHand);
            engravedAverage = await db.Set<VariantCost>().Where(x => x.ProductVariantId == Engraved).Select(x => (decimal?)x.AverageCost).SingleOrDefaultAsync();
        }
        var blankBefore = await StockAsync(app, Blank);
        var engravedBefore = await StockAsync(app, Engraved);

        app.ActAs(AdminId, "Admin");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Conversions(sp).ConvertAsync(Dto(1, reason: " "))));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Conversions(sp).ConvertAsync(new StockConversionCreateDto
        {
            WarehouseId = WarehouseId, FromVariantId = Blank, ToVariantId = Blank, Quantity = 1, Reason = "x"
        })));
        // Hàng đã giữ cho đơn không được đem đi khắc
        Assert.Contains("không đủ", (await Assert.ThrowsAsync<BadRequestException>(() =>
            app.RunAsync(sp => Conversions(sp).ConvertAsync(Dto(blankBefore.OnHand - blankBefore.Reserved + 1))))).Message);
        // Nhân viên kho không phụ trách kho này → 403
        app.ActAs(3, "Warehouse");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Conversions(sp).ConvertAsync(Dto(2))));

        app.ActAs(AdminId, "Admin");
        var done = await app.RunAsync(sp => Conversions(sp).ConvertAsync(Dto(2)));
        Assert.Equal((100_000m, 20_000m, 2), (done.SourceUnitCost!.Value, done.ExtraUnitCost!.Value, done.Quantity));
        Assert.Equal((blankBefore.OnHand - 2, blankBefore.Reserved), await StockAsync(app, Blank));
        Assert.Equal((engravedBefore.OnHand + 2, engravedBefore.Reserved), await StockAsync(app, Engraved));

        await using (var db = app.CreateDbContext())
        {
            var lines = await db.Set<InventoryTransaction>().AsNoTracking().Where(x => x.StockConversionId == done.ConversionId).ToListAsync();
            Assert.Equal((100_000m, 120_000m), (lines.Single(x => x.Type == InventoryTransactionType.ConvertOut).UnitCost!.Value,
                lines.Single(x => x.Type == InventoryTransactionType.ConvertIn).UnitCost!.Value));
            Assert.All(lines, x => Assert.Equal(InventorySourceType.Conversion, x.SourceType));
            var average = await db.Set<VariantCost>().Where(x => x.ProductVariantId == Engraved).Select(x => x.AverageCost).SingleAsync();
            Assert.Equal(InventoryCostRules.NewAverage(existingAll, engravedAverage, 2, 120_000m), average);
            Assert.Equal(100_000m, await db.Set<VariantCost>().Where(x => x.ProductVariantId == Blank).Select(x => x.AverageCost).SingleAsync());
        }
        Assert.Single(await app.RunAsync(sp => Conversions(sp).GetByWarehouseAsync(WarehouseId)));
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData(50.0, null, 50.0)]
    [InlineData(null, 7.0, 7.0)]
    [InlineData(50.0, 7.0, 57.0)]
    public void Target_cost_is_source_plus_work(double? source, double? extra, double? expected) =>
        Assert.Equal((decimal?)expected, StockConversionRules.TargetUnitCost((decimal?)source, (decimal?)extra));
}
