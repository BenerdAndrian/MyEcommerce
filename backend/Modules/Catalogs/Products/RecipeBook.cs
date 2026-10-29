// s15v F&B (design/food-beverage.md §1): điểm mở rộng của lõi cho món làm khi gọi (ProductStockTracking.Recipe). Module tùy chọn
// FoodService cài RecipeBook; module tắt → NoRecipeBook (không món nào có định lượng → món làm khi gọi không bán được, fail closed).
public sealed record RecipeComponent(int IngredientVariantId, int Quantity);

// Tình trạng món tại một kho: có định lượng chưa, đang "tạm hết món" (bấm tay), còn làm được bao nhiêu phần (FB6)
public sealed record DishAvailability(bool HasRecipe, bool SoldOut, int PortionsLeft);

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
