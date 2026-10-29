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

public sealed class SellableStock(StoreDbContext db, IRecipeBook recipeBook) : ISellableStock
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
        if (dishIds.Count == 0)
            return rows;

        var recipes = await recipeBook.GetRecipesAsync(dishIds, ct);
        var ingredientIds = recipes.Values.SelectMany(x => x).Select(x => x.IngredientVariantId).Distinct().ToList();
        var ingredientStock = await db.Set<Stock>().AsNoTracking().Where(x => ingredientIds.Contains(x.ProductVariantID))
            .Select(x => new { x.WarehouseID, x.ProductVariantID, Available = x.OnHand - x.ReservedQuantity })
            .ToListAsync(ct);
        foreach (var warehouse in ingredientStock.GroupBy(x => x.WarehouseID))
        {
            var available = warehouse.ToDictionary(x => x.ProductVariantID, x => x.Available);
            var soldOut = await recipeBook.SoldOutAsync(warehouse.Key, dishIds, ct);
            foreach (var (dishId, recipe) in recipes)
            {
                var portions = soldOut.Contains(dishId) ? 0 : OrderLineStockRules.PortionsLeft(recipe, available);
                if (portions > 0)
                    rows.Add(new Stock { ProductVariantID = dishId, WarehouseID = warehouse.Key, OnHand = portions });
            }
        }
        return rows;
    }
}
