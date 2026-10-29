using ef;
using es;
using Microsoft.EntityFrameworkCore;

// s15v F&B (design/food-beverage.md §1 "trừ kho một chỗ", FB10): dòng đơn đụng kho theo snapshot OrderItem.StockTracking.
// Stocked → chính variant; Recipe → nguyên liệu đã chụp trên dòng (OrderItem.Ingredients, chia theo số lượng khi giao / nhả một phần);
// None → không đụng kho. Luật thuần ở OrderLineStockRules; IOrderLineStock là chỗ duy nhất các luồng gọi (quầy, đặt online, đổi địa chỉ,
// hủy, carrier lấy hàng, giao tại cửa hàng).
public static class OrderLineStockRules
{
    public const int MaxRecipeQuantity = 1_000_000;

    public static string NoRecipeMessage(string sku) => $"{sku}: món chưa có định lượng, chưa bán được.";
    public static string SoldOutMessage(string sku) => $"{sku}: tạm hết món.";

    // Nguyên liệu cho cả dòng: định lượng 1 phần × số phần, gộp theo nguyên liệu. ⚙️ checked: định lượng lớn × số lượng không tràn số âm.
    public static List<(int IngredientVariantId, int Quantity)> Ingredients(IReadOnlyList<RecipeComponent> recipe, int quantity) =>
        recipe.GroupBy(x => x.IngredientVariantId)
            .Select(g => (g.Key, checked(g.Sum(x => x.Quantity) * quantity)))
            .OrderBy(x => x.Key)
            .ToList();

    // Phần nguyên liệu của `quantity` phần trong dòng `lineQuantity` phần (giao / nhả một phần). Snapshot = định lượng × số phần nên chia hết.
    public static List<(int IngredientVariantId, int Quantity)> Portion(IEnumerable<(int IngredientVariantId, int Quantity)> lineIngredients,
        int lineQuantity, int quantity)
    {
        if (quantity <= 0 || quantity > lineQuantity)
            throw new InvalidOperationException($"Số phần {quantity} ngoài dòng {lineQuantity} phần.");
        return lineIngredients
            .Select(x => x.Quantity % lineQuantity == 0
                ? (x.IngredientVariantId, x.Quantity / lineQuantity * quantity)
                : throw new InvalidOperationException($"Nguyên liệu {x.IngredientVariantId} của dòng không chia đều theo phần."))
            .OrderBy(x => x.IngredientVariantId)
            .ToList();
    }

    // Lượng cần trừ ở kho cho các dòng (variant → số lượng): hàng có tồn = chính nó, món theo định lượng = nguyên liệu, không theo dõi = bỏ.
    // Dòng Recipe phải có định lượng (caller kiểm trước bằng NoRecipeMessage).
    public static Dictionary<int, int> Needs(IEnumerable<(int VariantId, int Quantity, ProductStockTracking Tracking)> lines,
        IReadOnlyDictionary<int, IReadOnlyList<RecipeComponent>> recipes) =>
        Needs(lines.Select(x => (x.VariantId, x.Quantity, x.Tracking, (IReadOnlyList<(int IngredientVariantId, int Quantity)>?)null)), recipes);

    // Ingredients (F&B 1d): nguyên liệu cả dòng đã tính theo tùy chọn chế biến (ModifierRules.LineIngredients); null = định lượng × số phần.
    public static Dictionary<int, int> Needs(
        IEnumerable<(int VariantId, int Quantity, ProductStockTracking Tracking, IReadOnlyList<(int IngredientVariantId, int Quantity)>? Ingredients)> lines,
        IReadOnlyDictionary<int, IReadOnlyList<RecipeComponent>> recipes)
    {
        var needs = new Dictionary<int, int>();
        void Add(int variantId, int quantity) => needs[variantId] = checked(needs.GetValueOrDefault(variantId) + quantity);
        foreach (var (variantId, quantity, tracking, lineIngredients) in lines)
        {
            if (tracking == ProductStockTracking.Stocked)
                Add(variantId, quantity);
            else if (tracking == ProductStockTracking.Recipe)
                foreach (var (ingredientId, needed) in lineIngredients ?? Ingredients(recipes[variantId], quantity))
                    Add(ingredientId, needed);
        }
        return needs;
    }

    // FB6: còn làm được bao nhiêu phần = min theo nguyên liệu của ⌊còn trống / định lượng⌋; công thức rỗng → 0
    public static int PortionsLeft(IReadOnlyList<RecipeComponent> recipe, IReadOnlyDictionary<int, int> available)
    {
        var perPortion = Ingredients(recipe, 1);
        if (perPortion.Count == 0)
            return 0;
        return perPortion.Min(x => Math.Max(0, available.GetValueOrDefault(x.IngredientVariantId)) / x.Quantity);
    }

    public const string MadeToOrderNoDeliveryMessage =
        "Món làm khi gọi chỉ giao hỏa tốc trong bán kính của cửa hàng / kho còn làm được món; địa chỉ này hiện không giao được món.";

    // FB17: món làm khi gọi chỉ giao hỏa tốc (trong bán kính hỏa tốc của kho) hoặc khách nhận tại cửa hàng
    public static bool AllowsDelivery(ShippingMethodType method) =>
        method is ShippingMethodType.Superfast or ShippingMethodType.StorePickup;

    // Chụp nguyên liệu lên dòng khi tạo đơn (Recipe); dòng khác chỉ ghi cách theo dõi
    // lineIngredients: đã tính theo tùy chọn chế biến (null = định lượng × số phần)
    public static void ApplyRecipe(OrderItem item, ProductStockTracking tracking, IReadOnlyDictionary<int, IReadOnlyList<RecipeComponent>> recipes,
        IReadOnlyList<(int IngredientVariantId, int Quantity)>? lineIngredients = null)
    {
        item.StockTracking = tracking;
        if (tracking != ProductStockTracking.Recipe)
            return;
        item.Ingredients = (lineIngredients ?? Ingredients(recipes[item.ProductVariantID], item.Quantity))
            .Select(x => new OrderItemIngredient { IngredientVariantId = x.IngredientVariantId, Quantity = x.Quantity })
            .ToList();
    }
}

// Không SaveChanges (transaction của caller). orderItemId = 0 (không rõ dòng) → coi như hàng có tồn của variantId.
public interface IOrderLineStock
{
    Task ReserveAsync(int orderItemId, int variantId, int warehouseId, int quantity, CancellationToken ct = default);
    Task ReleaseAsync(int orderItemId, int variantId, int warehouseId, int quantity, CancellationToken ct = default);
    // Từ phần đang giữ → đã bán (sổ kho theo đơn: giá vốn). Món: số đã bán tính cho món.
    Task SellAsync(int orderItemId, int variantId, int warehouseId, int quantity, int orderId, CancellationToken ct = default);
    // Đã bán → về lại kho đúng giá vốn đã xuất (hủy món chưa làm / trả hàng)
    Task RestockAsync(int orderItemId, int variantId, int warehouseId, int quantity, string reason, int orderId, CancellationToken ct = default);
}

public sealed class OrderLineStock(StoreDbContext db, IInventoryService inventory) : IOrderLineStock
{
    public async Task ReserveAsync(int orderItemId, int variantId, int warehouseId, int quantity, CancellationToken ct = default)
    {
        var line = await LineAsync(orderItemId, ct);
        if (Tracking(line) == ProductStockTracking.Stocked)
            await inventory.ReserveStockAsync(new ReserveInventoryDto { ProductVariantID = variantId, WarehouseID = warehouseId, ReservedProductQuantity = quantity });
        else if (Tracking(line) == ProductStockTracking.Recipe)
            foreach (var (ingredientId, needed) in Portion(line!, quantity))
                await inventory.ReserveStockAsync(new ReserveInventoryDto { ProductVariantID = ingredientId, WarehouseID = warehouseId, ReservedProductQuantity = needed });
    }

    public async Task ReleaseAsync(int orderItemId, int variantId, int warehouseId, int quantity, CancellationToken ct = default)
    {
        var line = await LineAsync(orderItemId, ct);
        if (Tracking(line) == ProductStockTracking.Stocked)
            await inventory.ReleaseStockAsync(new ReleaseInventoryDto { ProductVariantID = variantId, WarehouseID = warehouseId, ReleasedProductQuantity = quantity });
        else if (Tracking(line) == ProductStockTracking.Recipe)
            foreach (var (ingredientId, held) in Portion(line!, quantity))
                await inventory.ReleaseStockAsync(new ReleaseInventoryDto { ProductVariantID = ingredientId, WarehouseID = warehouseId, ReleasedProductQuantity = held });
    }

    public async Task SellAsync(int orderItemId, int variantId, int warehouseId, int quantity, int orderId, CancellationToken ct = default)
    {
        var line = await LineAsync(orderItemId, ct);
        if (Tracking(line) == ProductStockTracking.Stocked)
            await inventory.SaleStockAsync(new SaleInventoryDto { ProductVariantID = variantId, WarehouseID = warehouseId, SaleProductQuantity = quantity, OrderId = orderId });
        else if (Tracking(line) == ProductStockTracking.Recipe)
            await inventory.SellIngredientsAsync(line!.ProductVariantID, quantity, warehouseId, Portion(line, quantity), orderId);
    }

    public async Task RestockAsync(int orderItemId, int variantId, int warehouseId, int quantity, string reason, int orderId, CancellationToken ct = default)
    {
        var line = await LineAsync(orderItemId, ct);
        if (Tracking(line) == ProductStockTracking.Stocked)
            await inventory.RestockReturnedAsync(variantId, warehouseId, quantity, reason, orderId);
        else if (Tracking(line) == ProductStockTracking.Recipe)
            await inventory.RestockIngredientsAsync(line!.ProductVariantID, quantity, warehouseId, Portion(line, quantity), reason, orderId);
    }

    private static ProductStockTracking Tracking(OrderItem? line) => line?.StockTracking ?? ProductStockTracking.Stocked;

    private static List<(int IngredientVariantId, int Quantity)> Portion(OrderItem line, int quantity) =>
        OrderLineStockRules.Portion(line.Ingredients.Select(x => (x.IngredientVariantId, x.Quantity)), line.Quantity, quantity);

    // Dòng đang được theo dõi trong request (vừa tạo / đã nạp) dùng luôn; món làm khi gọi cần nguyên liệu đã chụp → nạp nếu chưa có
    private async Task<OrderItem?> LineAsync(int orderItemId, CancellationToken ct)
    {
        if (orderItemId <= 0)
            return null;
        var line = db.Set<OrderItem>().Local.FirstOrDefault(x => x.Id == orderItemId)
                   ?? await db.Set<OrderItem>().Include(x => x.Ingredients).SingleOrDefaultAsync(x => x.Id == orderItemId, ct);
        if (line is { StockTracking: ProductStockTracking.Recipe, Ingredients.Count: 0 })
            await db.Entry(line).Collection(x => x.Ingredients).LoadAsync(ct);
        return line;
    }
}
