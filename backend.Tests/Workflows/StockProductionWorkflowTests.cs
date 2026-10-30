using backend.Tests.Infrastructure;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// F&B 2a (design/food-step2.md SX1–SX10): công thức mẻ + phiếu nấu mẻ — trừ nguyên liệu, cộng bán thành phẩm, giá vốn theo nguyên liệu
// đã dùng / sản lượng thực tế, gửi lại cùng khóa, thiếu nguyên liệu không ghi gì, đảo phiếu một lần, chặn vòng lặp, món dùng bán thành phẩm.
public class StockProductionWorkflowTests
{
    private const int AdminId = 1;
    private const int StaffId = 20;
    private const int WarehouseId = 1;

    private static IStockProductionService Production(IServiceProvider sp) => sp.GetRequiredService<IStockProductionService>();

    private static async Task<int> ProductAsync(AppHarness app, string sku, int onHand = 0, decimal unitCost = 0,
        ProductType type = ProductType.Ingredient, ProductStockTracking tracking = ProductStockTracking.Stocked)
    {
        app.ActAs(AdminId, "Admin");
        var product = await app.RunAsync(sp => sp.GetRequiredService<IProductService>().CreateProduct(new CreateProductDto
        {
            ProductName = "SP " + sku, Description = "2a", CategoryID = 1, ProductType = type, StockTracking = tracking, Price = type == ProductType.Ingredient ? 0 : 30_000,
            Sku = sku, InitialStocks = onHand > 0 ? [new InitialStockDto { WarehouseId = WarehouseId, Quantity = onHand, UnitCost = unitCost }] : []
        }));
        return product.DefaultVariantId!.Value;
    }

    private static async Task<int> OnHandAsync(AppHarness app, int variantId)
    {
        await using var db = app.CreateDbContext();
        return await db.Set<Stock>().Where(x => x.ProductVariantID == variantId && x.WarehouseID == WarehouseId).Select(x => x.OnHand).SingleOrDefaultAsync();
    }

    private static async Task<(int Bags, int Water, int Tea)> TeaSetupAsync(AppHarness app)
    {
        var bags = await ProductAsync(app, "TUI-LOC", 40, 2_000);
        var water = await ProductAsync(app, "NUOC-ML", 10_000, 1);
        var tea = await ProductAsync(app, "TRA-PHA");
        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => Production(sp).SetRecipeAsync(tea, new ProductionRecipeUpsertDto
        {
            BatchYield = 2_000, Lines = [new() { InputVariantId = bags, Quantity = 10 }, new() { InputVariantId = water, Quantity = 2_000 }]
        }));
        await using var db = app.CreateDbContext();
        db.Users.Add(new User { Id = StaffId, UserName = "sx-staff", Email = "sx@shop.invalid", RoleID = 4, HashedPassword = PasswordHashing.DisabledPasswordMarker });
        db.Set<UserWarehouse>().Add(new UserWarehouse { UserId = StaffId, WarehouseId = WarehouseId, CreatedAt = DateTime.UtcNow, CreatedByUserId = AdminId });
        await db.SaveChangesAsync();
        return (bags, water, tea);
    }

    [Fact]
    public void Rules_plan_cost_and_cycles()
    {
        Assert.NotNull(ProductionRules.ValidateRecipe(1, 0, [(2, 1)]));
        Assert.NotNull(ProductionRules.ValidateRecipe(1, 10, [(1, 1)]));
        Assert.NotNull(ProductionRules.ValidateRecipe(1, 10, [(2, 1), (2, 3)]));
        Assert.Null(ProductionRules.ValidateRecipe(1, 10, [(2, 1), (3, 3)]));
        var graph = new Dictionary<int, IReadOnlyCollection<int>> { [2] = [3], [3] = [4] };
        Assert.True(ProductionRules.CreatesCycle(4, [2], graph));
        Assert.False(ProductionRules.CreatesCycle(5, [2], graph));

        var plan = ProductionRules.Plan(2_000, [(7, 10), (8, 2_000)], 3, null, [(7, 25)]);
        Assert.Equal((6_000, 6_000), (plan.PlannedYield, plan.ActualYield));
        Assert.Equal([(7, 30, 25), (8, 6_000, 6_000)], plan.Lines);
        Assert.Throws<BadRequestException>(() => ProductionRules.Plan(2_000, [(7, 10)], 0, null, null));
        Assert.Throws<BadRequestException>(() => ProductionRules.Plan(2_000, [(7, 10)], 1, null, [(9, 1)]));
        Assert.Throws<BadRequestException>(() => ProductionRules.Plan(2_000, [(7, 10)], 1, null, [(7, 0)]));
        Assert.Equal((44_000m, 11m), ProductionRules.Cost([(20, 2_000m), (4_000, 1m)], 4_000));
        Assert.Equal((0m, (decimal?)null), ProductionRules.Cost([(20, null)], 4_000));
    }

    [Fact]
    public async Task Batches_move_stock_and_cost_replay_and_shortage_saves_nothing()
    {
        await using var app = new AppHarness();
        var (bags, water, tea) = await TeaSetupAsync(app);
        app.ActAs(StaffId, "Warehouse");
        var request = new ProduceDto { IdempotencyKey = "tea-1", OutputVariantId = tea, Batches = 2 };
        var first = await app.RunAsync(sp => Production(sp).ProduceAsync(WarehouseId, request));
        Assert.Equal((4_000, 4_000, 44_000m, 11m), (first.PlannedYield, first.ActualYield, first.InputCost, first.UnitCost!.Value));
        Assert.Equal(first.ProductionId, (await app.RunAsync(sp => Production(sp).ProduceAsync(WarehouseId, request))).ProductionId);
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Production(sp).ProduceAsync(WarehouseId, new ProduceDto { IdempotencyKey = "tea-1", OutputVariantId = tea, Batches = 3 })));
        Assert.Equal((20, 6_000, 4_000), (await OnHandAsync(app, bags), await OnHandAsync(app, water), await OnHandAsync(app, tea)));

        // Mẻ lệch: dùng 12 túi, đo được 1 800 ml → giá 14.4444 / ml
        var second = await app.RunAsync(sp => Production(sp).ProduceAsync(WarehouseId, new ProduceDto
        {
            IdempotencyKey = "tea-2", OutputVariantId = tea, Batches = 1, ActualYield = 1_800, ActualInputs = [new() { InputVariantId = bags, Quantity = 12 }]
        }));
        Assert.Equal((10, 12, 14.4444m), (second.Lines.Single(x => x.InputVariantId == bags).PlannedQuantity, second.Lines.Single(x => x.InputVariantId == bags).ActualQuantity, second.UnitCost!.Value));
        Assert.Equal((8, 5_800), (await OnHandAsync(app, bags), await OnHandAsync(app, tea)));

        // Thiếu túi lọc (cần 10, còn 8) → 400, không ghi gì
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Production(sp).ProduceAsync(WarehouseId, new ProduceDto { IdempotencyKey = "tea-3", OutputVariantId = tea })));
        Assert.Equal((8, 4_000, 5_800), (await OnHandAsync(app, bags), await OnHandAsync(app, water), await OnHandAsync(app, tea)));
        await using var db = app.CreateDbContext();
        Assert.Equal(2, await db.Set<StockProduction>().CountAsync());
        var produced = await db.Set<InventoryTransaction>().Where(x => x.Type == InventoryTransactionType.ProductionIn).Select(x => x.UnitCost).ToListAsync();
        Assert.Equal([11m, 14.4444m], produced.Select(x => x!.Value).OrderBy(x => x));

        // SX10: món dùng 50 ml trà pha sẵn → còn 116 phần (chỉ tính bán thành phẩm đang có)
        var dish = await ProductAsync(app, "TRA-SUA", type: ProductType.Regular, tracking: ProductStockTracking.Recipe);
        await app.RunAsync(sp => sp.GetRequiredService<IFoodMenuService>().SetRecipeAsync(dish,
            new RecipeUpsertDto { Lines = [new RecipeLineInputDto { IngredientVariantId = tea, Quantity = 50 }] }));
        var availability = await app.RunAsync(sp => sp.GetRequiredService<IRecipeBook>().AvailabilityAsync(WarehouseId, [dish]));
        Assert.Equal(116, availability[dish].PortionsLeft);
    }

    [Fact]
    public async Task Reverse_once_only_while_output_is_still_free()
    {
        await using var app = new AppHarness();
        var (bags, water, tea) = await TeaSetupAsync(app);
        app.ActAs(StaffId, "Warehouse");
        var first = await app.RunAsync(sp => Production(sp).ProduceAsync(WarehouseId, new ProduceDto { IdempotencyKey = "a", OutputVariantId = tea, Batches = 2 }));
        var second = await app.RunAsync(sp => Production(sp).ProduceAsync(WarehouseId, new ProduceDto { IdempotencyKey = "b", OutputVariantId = tea }));

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Production(sp).ReverseAsync(second.ProductionId, new ReverseProductionDto { Reason = " " })));
        var undone = await app.RunAsync(sp => Production(sp).ReverseAsync(second.ProductionId, new ReverseProductionDto { Reason = "Nấu nhầm" }));
        Assert.True(undone.Reversed);
        Assert.Equal((20, 6_000, 4_000), (await OnHandAsync(app, bags), await OnHandAsync(app, water), await OnHandAsync(app, tea)));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Production(sp).ReverseAsync(second.ProductionId, new ReverseProductionDto { Reason = "lần hai" })));

        // Đã dùng / hủy bớt trà → không đủ để đảo phiếu đầu: 400, phiếu vẫn chưa đảo, tồn không đổi
        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IStockWriteOffService>().CreateAsync(
            new StockWriteOffRequest(WarehouseId, StockWriteOffKind.Disposal, null, "Trà để quá giờ", [(tea, 100)], "w1")));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Production(sp).ReverseAsync(first.ProductionId, new ReverseProductionDto { Reason = "Sai" })));
        Assert.False((await app.RunAsync(sp => Production(sp).GetAsync(first.ProductionId))).Reversed);
        Assert.Equal((20, 3_900), (await OnHandAsync(app, bags), await OnHandAsync(app, tea)));
    }

    [Fact]
    public async Task Recipes_need_stocked_items_no_cycles_versions_and_operator_scope()
    {
        await using var app = new AppHarness();
        var (bags, water, tea) = await TeaSetupAsync(app);
        app.ActAs(AdminId, "Admin");
        var current = await app.RunAsync(sp => Production(sp).GetRecipeAsync(tea));
        Assert.Equal((2_000, 1, 2), (current.BatchYield, current.Version, current.Lines.Count));

        // Nhiều cấp được, vòng lặp không: trà sữa nền từ trà pha sẵn; rồi trà pha sẵn lại cần trà sữa nền → 400
        var milkTea = await ProductAsync(app, "TRA-SUA-NEN");
        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => Production(sp).SetRecipeAsync(milkTea, new ProductionRecipeUpsertDto { BatchYield = 1_000, Lines = [new() { InputVariantId = tea, Quantity = 800 }] }));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Production(sp).SetRecipeAsync(tea,
            new ProductionRecipeUpsertDto { BatchYield = 2_000, Version = 1, Lines = [new() { InputVariantId = milkTea, Quantity = 1 }] })));
        // Version cũ → 409; sửa đúng version → version 2
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Production(sp).SetRecipeAsync(tea,
            new ProductionRecipeUpsertDto { BatchYield = 1_500, Version = 7, Lines = [new() { InputVariantId = bags, Quantity = 8 }] })));
        var edited = await app.RunAsync(sp => Production(sp).SetRecipeAsync(tea,
            new ProductionRecipeUpsertDto { BatchYield = 1_500, Version = 1, Lines = [new() { InputVariantId = bags, Quantity = 8 }, new() { InputVariantId = water, Quantity = 1_500 }] }));
        Assert.Equal((1_500, 2), (edited.BatchYield, edited.Version));
        // Món làm khi gọi không có tồn → không làm nguyên liệu / thành phẩm của mẻ
        var dish = await ProductAsync(app, "MON", type: ProductType.Regular, tracking: ProductStockTracking.Recipe);
        app.ActAs(AdminId, "Admin");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Production(sp).SetRecipeAsync(milkTea,
            new ProductionRecipeUpsertDto { BatchYield = 1, Lines = [new() { InputVariantId = dish, Quantity = 1 }] })));

        // Nhân viên kho chỉ nấu ở kho mình; khách không thao tác
        app.ActAs(StaffId, "Warehouse");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Production(sp).ProduceAsync(2, new ProduceDto { IdempotencyKey = "x", OutputVariantId = tea })));
        app.ActAs(3, "Customer");
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => Production(sp).ListAsync(WarehouseId, null, null)));
    }
}
