// s15v F&B (design/food-beverage.md §1): điểm mở rộng của lõi cho món làm khi gọi (ProductStockTracking.Recipe). Module tùy chọn
// FoodService cài RecipeBook; module tắt → NoRecipeBook (không món nào có định lượng → món làm khi gọi không bán được, fail closed).
public sealed record RecipeComponent(int IngredientVariantId, int Quantity);

// Tình trạng món tại một kho: có định lượng chưa, đang "tạm hết món" (bấm tay), còn làm được bao nhiêu phần (FB6).
// PortionsLeft = phần DÙNG ĐƯỢC (cấu hình mặc định, bỏ hàng đang giữ cho đơn + hàng hết hạn) — bán / cảnh báo / online dùng số này.
// PortionsIncludingExpired = nếu dùng cả hàng hết hạn (sau khi quản lý kiểm tra + đổi hạn lô có lý do); PortionsOnHand = theo tồn hiện có.
public sealed record DishAvailability(bool HasRecipe, bool SoldOut, int PortionsLeft)
{
    public int PortionsIncludingExpired { get; init; }
    public int PortionsOnHand { get; init; }
    public int PortionsBlockedByExpiry => Math.Max(0, PortionsIncludingExpired - PortionsLeft);
    public int PortionsHeldForOrders => Math.Max(0, PortionsOnHand - PortionsIncludingExpired);
}

// Tồn một hàng (nguyên liệu hoặc hàng bán thường) tại kho: hiện có, đang giữ cho đơn, đã hết hạn (module lô; 0 khi không theo lô).
// UsableFree là luật duy nhất cho "còn bán / dùng được" ở thực đơn, quầy, online, màn hình tồn kho.
public sealed record IngredientStock(int OnHand, int Reserved, int Expired)
{
    public static readonly IngredientStock None = new(0, 0, 0);
    // Còn trống (chưa giữ cho đơn), kể cả hàng hết hạn
    public int Free => Math.Max(0, OnHand - Reserved);
    // Còn trống VÀ còn hạn: giữ hàng chỉ nhận hàng còn hạn (IStockLotLedger.EnsureReservableAsync) → phần giữ trừ vào hàng còn hạn trước
    public int UsableFree => Math.Max(0, OnHand - Math.Clamp(Expired, 0, Math.Max(0, OnHand)) - Reserved);
}

public sealed record PortionCounts(int Usable, int IncludingExpired, int OnHand);

// Luật thuần (FB6 + 3a LT5): một chỗ tính "còn làm được bao nhiêu phần" cho thực đơn, quầy, online, cảnh báo, chi tiết món
public static class PortionRules
{
    // perPortion: định lượng 1 phần đã cộng tùy chọn chế biến; mỗi con số = min theo nguyên liệu của ⌊lượng / định lượng⌋; rỗng → 0
    public static PortionCounts Count(IReadOnlyList<(int IngredientVariantId, int Quantity)> perPortion, IReadOnlyDictionary<int, IngredientStock> stock)
    {
        if (perPortion.Count == 0)
            return new PortionCounts(0, 0, 0);
        IngredientStock Of(int id) => stock.GetValueOrDefault(id) ?? IngredientStock.None;
        return new PortionCounts(
            perPortion.Min(x => Of(x.IngredientVariantId).UsableFree / x.Quantity),
            perPortion.Min(x => Of(x.IngredientVariantId).Free / x.Quantity),
            perPortion.Min(x => Math.Max(0, Of(x.IngredientVariantId).OnHand) / x.Quantity));
    }
}

public interface IRecipeBook
{
    // Định lượng cho 1 phần của từng biến thể món (chỉ món có định lượng mới có trong kết quả)
    Task<IReadOnlyDictionary<int, IReadOnlyList<RecipeComponent>>> GetRecipesAsync(IReadOnlyCollection<int> dishVariantIds, CancellationToken ct = default);

    // Biến thể đang bấm "tạm hết món" tại kho này
    Task<IReadOnlySet<int>> SoldOutAsync(int warehouseId, IReadOnlyCollection<int> dishVariantIds, CancellationToken ct = default);

    Task<IReadOnlyDictionary<int, DishAvailability>> AvailabilityAsync(int warehouseId, IReadOnlyCollection<int> dishVariantIds, CancellationToken ct = default);
}

public sealed class NoRecipeBook : IRecipeBook
{
    public Task<IReadOnlyDictionary<int, IReadOnlyList<RecipeComponent>>> GetRecipesAsync(IReadOnlyCollection<int> dishVariantIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<int, IReadOnlyList<RecipeComponent>>>(new Dictionary<int, IReadOnlyList<RecipeComponent>>());

    public Task<IReadOnlySet<int>> SoldOutAsync(int warehouseId, IReadOnlyCollection<int> dishVariantIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<int>>(new HashSet<int>());

    public Task<IReadOnlyDictionary<int, DishAvailability>> AvailabilityAsync(int warehouseId, IReadOnlyCollection<int> dishVariantIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<int, DishAvailability>>(dishVariantIds.Distinct().ToDictionary(x => x, _ => new DishAvailability(false, false, 0)));
}
