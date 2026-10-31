using ef;
using es;
using Microsoft.EntityFrameworkCore;

// s15v F&B 1b (design/food-beverage.md FB6, FB17): "tồn bán được" theo kho cho phân bổ đơn online / giỏ / nhận tại cửa hàng.
// Hàng có tồn = dòng Stock thật; món làm khi gọi = dòng ẢO (OnHand = số phần còn làm được từ nguyên liệu ở kho đó, 0 khi kho bấm
// "tạm hết món", không có định lượng → không có dòng). Chỉ để LẬP kế hoạch — giữ thật luôn qua IOrderLineStock (kiểm lại nguyên liệu).
public interface ISellableStock
{
    // Không track; dòng ảo có Id 0
    Task<List<Stock>> ForVariantsAsync(IReadOnlyCollection<int> variantIds, CancellationToken ct = default);

    // Biến thể là món làm khi gọi (ProductStockTracking.Recipe)
    Task<IReadOnlySet<int>> MadeToOrderAsync(IReadOnlyCollection<int> variantIds, CancellationToken ct = default);
}

public sealed class SellableStock(StoreDbContext db, IRecipeBook recipeBook, IStockLotLedger lots) : ISellableStock
{
    public async Task<IReadOnlySet<int>> MadeToOrderAsync(IReadOnlyCollection<int> variantIds, CancellationToken ct = default)
    {
        var ids = variantIds.Distinct().ToList();
        return (await db.Set<ProductVariants>().AsNoTracking()
            .Where(x => ids.Contains(x.Id) && x.Product.StockTracking == ProductStockTracking.Recipe)
            .Select(x => x.Id).ToListAsync(ct)).ToHashSet();
    }

    public async Task<List<Stock>> ForVariantsAsync(IReadOnlyCollection<int> variantIds, CancellationToken ct = default)
    {
        var ids = variantIds.Distinct().ToList();
        var dishIds = (await MadeToOrderAsync(ids, ct)).ToList();
        var stocked = ids.Except(dishIds).ToList();
        var rows = await db.Set<Stock>().AsNoTracking().Where(x => stocked.Contains(x.ProductVariantID)).ToListAsync(ct);
        // Hàng theo lô: bỏ phần hết hạn khỏi tồn bán được (giữ hàng không nhận hàng hết hạn) — luật IngredientStock.UsableFree.
        // Dòng không track, chỉ để lập kế hoạch → sửa OnHand trên bản đọc, không ghi DB.
        foreach (var warehouse in rows.GroupBy(x => x.WarehouseID).ToList())
        {
            var expired = await lots.ExpiredQuantitiesAsync(warehouse.Key, warehouse.Select(x => x.ProductVariantID).ToList());
            foreach (var row in warehouse)
                if (expired.GetValueOrDefault(row.ProductVariantID) is var quantity and > 0)
                    row.OnHand = row.ReservedQuantity + new IngredientStock(row.OnHand, row.ReservedQuantity, quantity).UsableFree;
        }
        if (dishIds.Count == 0)
            return rows;

        var recipes = await recipeBook.GetRecipesAsync(dishIds, ct);
        var ingredientIds = recipes.Values.SelectMany(x => x).Select(x => x.IngredientVariantId).Distinct().ToList();
        var warehouses = await db.Set<Stock>().AsNoTracking().Where(x => ingredientIds.Contains(x.ProductVariantID))
            .Select(x => x.WarehouseID).Distinct().ToListAsync(ct);
        // Một luật cho mọi kênh: phần dùng được (cấu hình mặc định, bỏ hàng đang giữ + hàng hết hạn) — IRecipeBook / PortionRules
        foreach (var warehouseId in warehouses)
            foreach (var (dishId, availability) in await recipeBook.AvailabilityAsync(warehouseId, recipes.Keys.ToList(), ct))
                if (availability is { HasRecipe: true, SoldOut: false, PortionsLeft: > 0 })
                    rows.Add(new Stock { ProductVariantID = dishId, WarehouseID = warehouseId, OnHand = availability.PortionsLeft });
        return rows;
    }
}
