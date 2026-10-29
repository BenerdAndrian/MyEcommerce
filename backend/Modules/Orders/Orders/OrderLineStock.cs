using es;

// s15v F&B (design/food-beverage.md §1 "trừ kho một chỗ", FB10): dòng đơn đụng kho theo snapshot OrderItem.StockTracking.
// Stocked → chính variant; Recipe → nguyên liệu đã chụp trên dòng (OrderItem.Ingredients); None → không đụng kho.
// Luật thuần ở OrderLineStockRules; OrderLineStock là chỗ duy nhất các luồng gọi để giữ / xuất / nhập lại một dòng.
public static class OrderLineStockRules
{
    public const int MaxRecipeQuantity = 1_000_000;

    public static string NoRecipeMessage(string sku) => $"{sku}: món chưa có định lượng, chưa bán được.";
    public static string SoldOutMessage(string sku) => $"{sku}: tạm hết món.";
    public const string MadeToOrderOnlyAtCounterMessage =
        "Món làm khi gọi / không theo dõi tồn chỉ bán ngay tại quầy (tiền mặt hoặc chuyển khoản xác nhận ngay), chưa nhận giữ chờ.";

    // Nguyên liệu cho cả dòng: định lượng 1 phần × số phần, gộp theo nguyên liệu. ⚙️ checked: định lượng lớn × số lượng không tràn số âm.
    public static List<(int IngredientVariantId, int Quantity)> Ingredients(IReadOnlyList<RecipeComponent> recipe, int quantity) =>
        recipe.GroupBy(x => x.IngredientVariantId)
            .Select(g => (g.Key, checked(g.Sum(x => x.Quantity) * quantity)))
            .OrderBy(x => x.Key)
            .ToList();

    // Lượng cần trừ ở kho cho các dòng (variant → số lượng): hàng có tồn = chính nó, món theo định lượng = nguyên liệu, không theo dõi = bỏ.
    // Dòng Recipe phải có định lượng (caller kiểm trước bằng NoRecipeMessage).
    public static Dictionary<int, int> Needs(IEnumerable<(int VariantId, int Quantity, ProductStockTracking Tracking)> lines,
        IReadOnlyDictionary<int, IReadOnlyList<RecipeComponent>> recipes)
    {
        var needs = new Dictionary<int, int>();
        void Add(int variantId, int quantity) => needs[variantId] = checked(needs.GetValueOrDefault(variantId) + quantity);
        foreach (var (variantId, quantity, tracking) in lines)
        {
            if (tracking == ProductStockTracking.Stocked)
                Add(variantId, quantity);
            else if (tracking == ProductStockTracking.Recipe)
                foreach (var (ingredientId, needed) in Ingredients(recipes[variantId], quantity))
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
}

public static class OrderLineStock
{
    // Chụp nguyên liệu lên dòng khi tạo đơn (Recipe); dòng khác giữ nguyên
    public static void ApplyRecipe(OrderItem item, ProductStockTracking tracking, IReadOnlyDictionary<int, IReadOnlyList<RecipeComponent>> recipes)
    {
        item.StockTracking = tracking;
        if (tracking != ProductStockTracking.Recipe)
            return;
        item.Ingredients = OrderLineStockRules.Ingredients(recipes[item.ProductVariantID], item.Quantity)
            .Select(x => new OrderItemIngredient { IngredientVariantId = x.IngredientVariantId, Quantity = x.Quantity })
            .ToList();
    }

    // Giữ (+ xuất bán) một dòng tại kho của dòng. Không SaveChanges (transaction của caller).
    public static async Task ReserveAndSellAsync(IInventoryService inventory, OrderItem item, int orderId, bool reserveOnly)
    {
        switch (item.StockTracking)
        {
            case ProductStockTracking.Stocked:
                await inventory.ReserveStockAsync(new ReserveInventoryDto { ProductVariantID = item.ProductVariantID, WarehouseID = item.WarehouseId, ReservedProductQuantity = item.Quantity });
                if (!reserveOnly)
                    await inventory.SaleStockAsync(new SaleInventoryDto { ProductVariantID = item.ProductVariantID, WarehouseID = item.WarehouseId, SaleProductQuantity = item.Quantity, OrderId = orderId });
                break;
            case ProductStockTracking.Recipe:
                await inventory.ConsumeIngredientsAsync(item.ProductVariantID, item.Quantity, item.WarehouseId, Snapshot(item), orderId, reserveOnly);
                break;
        }
    }

    // Hàng / nguyên liệu đã xuất về lại kho (hủy đơn chưa làm). Recipe cần Include OrderItem.Ingredients.
    public static async Task RestockAsync(IInventoryService inventory, OrderItem item, string reason, int orderId)
    {
        switch (item.StockTracking)
        {
            case ProductStockTracking.Stocked:
                await inventory.RestockReturnedAsync(item.ProductVariantID, item.WarehouseId, item.Quantity, reason, orderId);
                break;
            case ProductStockTracking.Recipe:
                await inventory.RestockIngredientsAsync(item.ProductVariantID, item.Quantity, item.WarehouseId, Snapshot(item), reason, orderId);
                break;
        }
    }

    private static List<(int IngredientVariantId, int Quantity)> Snapshot(OrderItem item) =>
        item.Ingredients.Select(x => (x.IngredientVariantId, x.Quantity)).ToList();
}
