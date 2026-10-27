using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Promotions;

// Nhánh tính khuyến mãi của PromotionEngine (s13, coverage Promotions 25 %): reward %/cố định theo đơn vị và
// theo tổng, trần giảm, ưu tiên + cộng dồn, độ cụ thể của target, điều kiện cấp đơn/cấp item, AND/OR,
// validate rule khi tạo. Khuyến mãi tạo qua IPromotionService thật; giá đọc từ DB seed (không hardcode).
public class PromotionEngineRulesTests
{
    private const int CustomerId = 3;

    private sealed record Line(int VariantId, int ProductId, int CategoryId, decimal Price);

    private static async Task<(AppHarness App, Line A, Line B)> SetupAsync()
    {
        var app = new AppHarness();
        await using var db = app.CreateDbContext();
        var lines = await db.Set<ProductVariants>().AsNoTracking()
            .Where(x => x.Id == 1 || x.Id == 3)
            .OrderBy(x => x.Id)
            .Select(x => new Line(x.Id, x.ProductID, x.Product.CategoryID, x.Price))
            .ToListAsync();
        Assert.Equal(2, lines.Count);
        Assert.NotEqual(lines[0].ProductId, lines[1].ProductId);
        app.ActAs(1, "Admin");
        return (app, lines[0], lines[1]);
    }

    private static CreatePromotionDto Promo(string code, int priority = 1, bool stackable = false) => new()
    {
        PromotionCode = code,
        PromotionName = "Test " + code,
        Description = "test",
        IsActive = true,
        IsStackable = stackable,
        Priority = priority,
        StartedAt = DateTime.UtcNow.AddDays(-1),
        EndedAt = DateTime.UtcNow.AddDays(1),
        UsageLimit = 100
    };

    private static CreatePromotionRewardDto Percent(decimal value, int? max = null, RewardApplicationScope scope = RewardApplicationScope.PerUnit) =>
        new() { PromotionRewardTypes = PromotionRewardTypes.DiscountPercentage, RewardApplicationScope = scope, Value = value, MaxDiscountAmount = max };

    private static CreatePromotionRewardDto Fixed(decimal value, RewardApplicationScope scope = RewardApplicationScope.PerUnit) =>
        new() { PromotionRewardTypes = PromotionRewardTypes.DiscountFixedPrice, RewardApplicationScope = scope, Value = value };

    private static CreatePromotionRuleDto Rule(PromotionRuleType type, PromotionOperator op, decimal value) =>
        new() { PromotionRuleType = type, PromotionOperator = op, Value = value };

    private static Task CreateAsync(AppHarness app, CreatePromotionDto dto) =>
        app.RunAsync(sp => sp.GetRequiredService<IPromotionService>().CreatePromotion(dto));

    private static Task<PromotionEvaluationResultDto> EvaluateAsync(AppHarness app, params (int Variant, int Qty)[] items) =>
        app.RunAsync(sp => sp.GetRequiredService<IPromotionEngine>().EvaluateAsync(
            items.Select(x => new OrderItemDto { ProductVariantId = x.Variant, Quantity = x.Qty }).ToList(), CustomerId));

    private static PromotionItemEvaluateResultDto ItemOf(PromotionEvaluationResultDto r, int variantId) =>
        r.Items.Single(x => x.ProductVariantId == variantId);

    [Fact]
    public async Task Percentage_per_unit_is_capped_by_max_discount_and_fixed_per_unit_never_exceeds_the_line()
    {
        var (app, a, b) = await SetupAsync();
        await using var _ = app;

        var pct = Promo("PCT");
        pct.PromotionTargets = [new() { ProductVariantId = a.VariantId }];
        pct.PromotionRewards = [Percent(10, max: 1000)];
        await CreateAsync(app, pct);

        var fixedHuge = Promo("FIX");
        fixedHuge.PromotionTargets = [new() { ProductVariantId = b.VariantId }];
        fixedHuge.PromotionRewards = [Fixed(b.Price * 10)];
        await CreateAsync(app, fixedHuge);

        var r = await EvaluateAsync(app, (a.VariantId, 2), (b.VariantId, 2));

        Assert.Equal(Math.Min(a.Price * 0.10m * 2, 1000m), ItemOf(r, a.VariantId).DiscountAmount);
        Assert.Equal(b.Price * 2, ItemOf(r, b.VariantId).DiscountAmount);       // không giảm quá giá trị dòng
        Assert.Equal(0m, ItemOf(r, b.VariantId).FinalAmount);
        Assert.Equal(r.Items.Sum(x => x.DiscountAmount) + r.Order.DiscountAmount, r.TotalDiscountAmount);
    }

    [Fact]
    public async Task Store_only_promotions_never_apply_to_online_checkout_and_old_ones_default_to_both()
    {
        var (app, a, _) = await SetupAsync();
        await using var _d = app;

        // C2: khuyến mại chỉ cho cửa hàng không giảm ở checkout online
        var storeOnly = Promo("STORE");
        storeOnly.Channels = PromotionChannels.Store;
        storeOnly.PromotionTargets = [new() { ProductVariantId = a.VariantId }];
        storeOnly.PromotionRewards = [Fixed(100)];
        await CreateAsync(app, storeOnly);
        Assert.Equal(0m, ItemOf(await EvaluateAsync(app, (a.VariantId, 1)), a.VariantId).DiscountAmount);

        // Bỏ trống kênh = cả hai (như khuyến mại cũ) → áp online; kênh không hợp lệ → 400
        var both = Promo("BOTH");
        both.PromotionTargets = [new() { ProductVariantId = a.VariantId }];
        both.PromotionRewards = [Fixed(50)];
        await CreateAsync(app, both);
        Assert.Equal(50m, ItemOf(await EvaluateAsync(app, (a.VariantId, 1)), a.VariantId).DiscountAmount);
        await using (var db = app.CreateDbContext())
            Assert.Equal(PromotionChannels.All, (await db.Set<es.Promotion>().AsNoTracking().SingleAsync(x => x.PromotionCode == "BOTH")).Channels);

        var invalid = Promo("BAD");
        invalid.Channels = (PromotionChannels)8;
        await Assert.ThrowsAsync<BadRequestException>(() => CreateAsync(app, invalid));
    }

    [Theory]
    [InlineData(PromotionChannels.Online, SalesChannel.Online, true)]
    [InlineData(PromotionChannels.Online, SalesChannel.Store, false)]
    [InlineData(PromotionChannels.Store, SalesChannel.Store, true)]
    [InlineData(PromotionChannels.All, SalesChannel.Store, true)]
    public void Channel_rule(PromotionChannels channels, SalesChannel channel, bool expected) =>
        Assert.Equal(expected, PromotionChannelRules.AppliesTo(channels, channel));

    [Fact]
    public async Task Total_scope_rewards_apply_once_per_line_not_per_unit()
    {
        var (app, a, _) = await SetupAsync();
        await using var _d = app;

        var p = Promo("TOTAL");
        p.PromotionTargets = [new() { ProductVariantId = a.VariantId }];
        p.PromotionRewards = [Fixed(500, RewardApplicationScope.Total)];
        await CreateAsync(app, p);

        var r = await EvaluateAsync(app, (a.VariantId, 3));
        Assert.Equal(Math.Min(500m, a.Price * 3), ItemOf(r, a.VariantId).DiscountAmount);
    }

    [Fact]
    public async Task Highest_priority_non_stackable_promotion_wins_alone()
    {
        var (app, a, _) = await SetupAsync();
        await using var _d = app;

        var low = Promo("LOW", priority: 1);
        low.PromotionTargets = [new() { ProductVariantId = a.VariantId }];
        low.PromotionRewards = [Fixed(100)];
        await CreateAsync(app, low);

        var high = Promo("HIGH", priority: 5);
        high.PromotionTargets = [new() { ProductId = a.ProductId }];
        high.PromotionRewards = [Fixed(10)];
        await CreateAsync(app, high);

        var item = ItemOf(await EvaluateAsync(app, (a.VariantId, 1)), a.VariantId);
        var applied = Assert.Single(item.Promotions);
        Assert.Equal("Test HIGH", applied.PromotionName);   // ưu tiên cao thắng dù giảm ít hơn
        Assert.Equal(10m, item.DiscountAmount);
    }

    [Fact]
    public async Task Same_priority_is_decided_by_the_more_specific_target()
    {
        var (app, a, _) = await SetupAsync();
        await using var _d = app;

        var category = Promo("CAT", priority: 2);
        category.PromotionTargets = [new() { CategoryId = a.CategoryId }];
        category.PromotionRewards = [Fixed(300)];
        await CreateAsync(app, category);

        var variant = Promo("VAR", priority: 2);
        variant.PromotionTargets = [new() { ProductVariantId = a.VariantId }];
        variant.PromotionRewards = [Fixed(50)];
        await CreateAsync(app, variant);

        var applied = Assert.Single(ItemOf(await EvaluateAsync(app, (a.VariantId, 1)), a.VariantId).Promotions);
        Assert.Equal("Test VAR", applied.PromotionName);    // variant (4) > category (2)
    }

    [Fact]
    public async Task Stackable_promotions_add_up_but_a_lower_non_stackable_one_is_dropped()
    {
        var (app, a, _) = await SetupAsync();
        await using var _d = app;

        foreach (var (code, priority, stackable, amount) in new[] { ("S1", 5, true, 100m), ("S2", 3, true, 200m), ("NS", 1, false, 999m) })
        {
            var p = Promo(code, priority, stackable);
            p.PromotionTargets = [new() { ProductVariantId = a.VariantId }];
            p.PromotionRewards = [Fixed(amount)];
            await CreateAsync(app, p);
        }

        var item = ItemOf(await EvaluateAsync(app, (a.VariantId, 1)), a.VariantId);
        Assert.Equal(["Test S1", "Test S2"], item.Promotions.Select(x => x.PromotionName).Order().ToArray());
        Assert.Equal(Math.Min(300m, a.Price), item.DiscountAmount);
    }

    [Theory]
    [InlineData(PromotionOperator.GreaterThanOrEqual, 0, true)]   // đúng ngưỡng
    [InlineData(PromotionOperator.GreaterThan, 0, false)]
    [InlineData(PromotionOperator.GreaterThanOrEqual, 1, false)]  // thiếu 1 đồng
    [InlineData(PromotionOperator.LessThan, 1, true)]
    [InlineData(PromotionOperator.LessThanOrEqual, 0, true)]
    [InlineData(PromotionOperator.Equal, 0, true)]
    [InlineData(PromotionOperator.NotEqual, 0, false)]
    public async Task Order_subtotal_rule_operators_respect_the_boundary(PromotionOperator op, int offsetFromSubtotal, bool applies)
    {
        var (app, a, _) = await SetupAsync();
        await using var _d = app;

        var p = Promo("ORDER");
        p.PromotionRules = [Rule(PromotionRuleType.OrderSubTotal, op, a.Price * 2 + offsetFromSubtotal)];
        p.PromotionRewards = [Fixed(1000, RewardApplicationScope.Total)];
        await CreateAsync(app, p);

        var r = await EvaluateAsync(app, (a.VariantId, 2));
        Assert.Equal(applies ? 1000m : 0m, r.Order.DiscountAmount);
        Assert.Equal(applies, r.Order.Promotions.Any());
    }

    [Fact]
    public async Task Order_level_fixed_discount_never_exceeds_the_order_value()
    {
        var (app, a, _) = await SetupAsync();
        await using var _d = app;

        var p = Promo("BIG");
        p.PromotionRules = [Rule(PromotionRuleType.OrderSubTotal, PromotionOperator.GreaterThan, 0)];
        p.PromotionRewards = [Fixed(a.Price * 100, RewardApplicationScope.Total)];
        await CreateAsync(app, p);

        var r = await EvaluateAsync(app, (a.VariantId, 1));
        Assert.Equal(a.Price, r.Order.DiscountAmount);
        Assert.Equal(0m, r.Order.FinalAmount);
    }

    [Fact]
    public async Task Item_quantity_rule_counts_only_the_target_and_logical_operators_combine_rules()
    {
        var (app, a, b) = await SetupAsync();
        await using var _d = app;

        // AND: số lượng target ≥ 3 VÀ tổng đơn ≥ 1 → cần 3 cái A (B không tính vào số lượng của target A)
        var and = Promo("AND", priority: 1, stackable: true);
        and.PromotionTargets = [new() { ProductVariantId = a.VariantId }];
        and.LogicalOperator = RuleLogicalOperator.And;
        and.PromotionRules = [Rule(PromotionRuleType.Quantity, PromotionOperator.GreaterThanOrEqual, 3), Rule(PromotionRuleType.OrderSubTotal, PromotionOperator.GreaterThanOrEqual, 1)];
        and.PromotionRewards = [Fixed(10)];
        await CreateAsync(app, and);

        // OR: số lượng target ≥ 100 HOẶC tổng đơn ≥ 1 → luôn thỏa
        var or = Promo("OR", priority: 1, stackable: true);
        or.PromotionTargets = [new() { ProductVariantId = a.VariantId }];
        or.LogicalOperator = RuleLogicalOperator.Or;
        or.PromotionRules = [Rule(PromotionRuleType.Quantity, PromotionOperator.GreaterThanOrEqual, 100), Rule(PromotionRuleType.OrderSubTotal, PromotionOperator.GreaterThanOrEqual, 1)];
        or.PromotionRewards = [Fixed(20)];
        await CreateAsync(app, or);

        var two = ItemOf(await EvaluateAsync(app, (a.VariantId, 2), (b.VariantId, 5)), a.VariantId);
        Assert.Equal(["Test OR"], two.Promotions.Select(x => x.PromotionName).ToArray());

        var three = ItemOf(await EvaluateAsync(app, (a.VariantId, 3)), a.VariantId);
        Assert.Equal(["Test AND", "Test OR"], three.Promotions.Select(x => x.PromotionName).Order().ToArray());
    }

    [Fact]
    public async Task Inactive_or_expired_promotions_are_ignored()
    {
        var (app, a, _) = await SetupAsync();
        await using var _d = app;

        var inactive = Promo("OFF");
        inactive.IsActive = false;
        inactive.PromotionTargets = [new() { ProductVariantId = a.VariantId }];
        inactive.PromotionRewards = [Fixed(10)];
        await CreateAsync(app, inactive);

        var expired = Promo("OLD");
        expired.StartedAt = DateTime.UtcNow.AddDays(-10);
        expired.EndedAt = DateTime.UtcNow.AddDays(-1);
        expired.PromotionTargets = [new() { ProductVariantId = a.VariantId }];
        expired.PromotionRewards = [Fixed(10)];
        await CreateAsync(app, expired);

        var r = await EvaluateAsync(app, (a.VariantId, 1));
        Assert.Equal(0m, r.TotalDiscountAmount);
        Assert.Empty(ItemOf(r, a.VariantId).Promotions);
    }

    // s13: rule engine không đánh giá được → trước đây tạo được và khuyến mãi âm thầm không bao giờ áp dụng
    [Fact]
    public async Task Rules_the_engine_cannot_evaluate_are_rejected_at_creation()
    {
        var (app, a, _) = await SetupAsync();
        await using var _d = app;

        var inOp = Promo("IN");
        inOp.PromotionRules = [Rule(PromotionRuleType.UserRank, PromotionOperator.In, 2)];
        inOp.PromotionRewards = [Fixed(10, RewardApplicationScope.Total)];
        await Assert.ThrowsAsync<BadRequestException>(() => CreateAsync(app, inOp));

        var noTarget = Promo("QTY");
        noTarget.PromotionRules = [Rule(PromotionRuleType.Quantity, PromotionOperator.GreaterThanOrEqual, 2)];
        noTarget.PromotionRewards = [Fixed(10, RewardApplicationScope.Total)];
        await Assert.ThrowsAsync<BadRequestException>(() => CreateAsync(app, noTarget));

        var negative = Promo("NEG");
        negative.PromotionRules = [Rule(PromotionRuleType.OrderSubTotal, PromotionOperator.GreaterThan, -1)];
        negative.PromotionRewards = [Fixed(10, RewardApplicationScope.Total)];
        await Assert.ThrowsAsync<BadRequestException>(() => CreateAsync(app, negative));

        // Hợp lệ: Quantity có target
        var ok = Promo("OKQ");
        ok.PromotionTargets = [new() { ProductVariantId = a.VariantId }];
        ok.PromotionRules = [Rule(PromotionRuleType.Quantity, PromotionOperator.GreaterThanOrEqual, 2)];
        ok.PromotionRewards = [Fixed(10)];
        await CreateAsync(app, ok);
    }

    // User s15: điều kiện hạng so theo RequiredPoints của hạng, không theo Id. "Vàng" tạo trước (Id nhỏ hơn)
    // nhưng điểm cao hơn "Bạc": khách hạng Bạc không được thỏa "≥ Vàng" (trước s15 thỏa vì Id Bạc > Id Vàng).
    [Fact]
    public async Task User_rank_rules_compare_rank_points_not_rank_ids()
    {
        var (app, a, _) = await SetupAsync();
        await using var __ = app;
        int gold, silver;
        await using (var db = app.CreateDbContext())
        {
            var g = new es.Rank { RankName = "Vàng", RequiredPoints = 1000, IsActive = true };
            db.Add(g);
            await db.SaveChangesAsync();
            var sv = new es.Rank { RankName = "Bạc", RequiredPoints = 100, IsActive = true };
            db.Add(sv);
            await db.SaveChangesAsync();
            (gold, silver) = (g.Id, sv.Id);
            Assert.True(silver > gold);
            db.Add(new es.UserRank { UserId = CustomerId, RankId = silver, CurrentPoints = 150, RecentUpRankAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }

        var goldOnly = Promo("GOLD");
        goldOnly.PromotionRules = [Rule(PromotionRuleType.UserRank, PromotionOperator.GreaterThanOrEqual, gold)];
        goldOnly.PromotionRewards = [Fixed(1000, RewardApplicationScope.Total)];
        await CreateAsync(app, goldOnly);
        Assert.Equal(0m, (await EvaluateAsync(app, (a.VariantId, 1))).TotalDiscountAmount);

        var silverUp = Promo("SILVER", priority: 2);
        silverUp.PromotionRules = [Rule(PromotionRuleType.UserRank, PromotionOperator.GreaterThanOrEqual, silver)];
        silverUp.PromotionRewards = [Fixed(500, RewardApplicationScope.Total)];
        await CreateAsync(app, silverUp);
        Assert.Equal(500m, (await EvaluateAsync(app, (a.VariantId, 1))).TotalDiscountAmount);

        // Hạng không tồn tại → từ chối khi tạo (trước được lưu và không bao giờ áp)
        var bogus = Promo("NORANK");
        bogus.PromotionRules = [Rule(PromotionRuleType.UserRank, PromotionOperator.Equal, 999_999)];
        bogus.PromotionRewards = [Fixed(1, RewardApplicationScope.Total)];
        await Assert.ThrowsAsync<BadRequestException>(() => CreateAsync(app, bogus));
    }

    // s15o: điều kiện số lượng / thành tiền tính trên đúng nhóm hàng của target (sản phẩm, variant, danh mục, tag),
    // không phải cả giỏ: hàng khác trong giỏ không giúp đạt điều kiện.
    public static TheoryData<string, PromotionRuleType> TargetRules => new()
    {
        { "product", PromotionRuleType.Quantity }, { "variant", PromotionRuleType.Quantity }, { "category", PromotionRuleType.Quantity }, { "tag", PromotionRuleType.Quantity },
        { "product", PromotionRuleType.Amount }, { "variant", PromotionRuleType.Amount }, { "category", PromotionRuleType.Amount }, { "tag", PromotionRuleType.Amount },
    };

    [Theory]
    [MemberData(nameof(TargetRules))]
    public async Task Quantity_and_amount_rules_count_only_the_target_group(string targetKind, PromotionRuleType ruleType)
    {
        var (app, a, b) = await SetupAsync();
        await using var _d = app;
        // Hàng "khác target": khác sản phẩm, variant, tag, và (cho trường hợp danh mục) chuyển sang danh mục khác
        if (b.CategoryId == a.CategoryId)
        {
            await using var db = app.CreateDbContext();
            var other = await db.Set<es.Category>().Where(x => x.Id != a.CategoryId).Select(x => x.Id).FirstAsync();
            (await db.Set<ef.Product>().SingleAsync(x => x.Id == b.ProductId)).CategoryID = other;
            await db.SaveChangesAsync();
        }
        int tagId = 0;
        if (targetKind == "tag")
        {
            await using var db = app.CreateDbContext();
            var tag = new es.Tag { TagCode = "S15O", Description = "d", Slug = "s15o", IsActive = true, CreatedAt = DateTime.UtcNow };
            db.Add(tag);
            await db.SaveChangesAsync();
            db.Add(new es.ProductTag { ProductId = a.ProductId, TagId = tag.Id });
            await db.SaveChangesAsync();
            tagId = tag.Id;
        }

        var p = Promo("TGT" + targetKind + ruleType);
        p.PromotionTargets = [targetKind switch
        {
            "product" => new() { ProductId = a.ProductId },
            "variant" => new() { ProductVariantId = a.VariantId },
            "category" => new() { CategoryId = a.CategoryId },
            _ => new() { TagId = tagId }
        }];
        p.PromotionRules = [Rule(ruleType, PromotionOperator.GreaterThanOrEqual, ruleType == PromotionRuleType.Quantity ? 2 : a.Price * 2)];
        p.PromotionRewards = [Fixed(100)];
        await CreateAsync(app, p);

        // 1 cái A + nhiều B (khác target) → chưa đạt; 2 cái A → đạt
        Assert.Equal(0m, ItemOf(await EvaluateAsync(app, (a.VariantId, 1), (b.VariantId, 5)), a.VariantId).DiscountAmount);
        Assert.Equal(200m, ItemOf(await EvaluateAsync(app, (a.VariantId, 2)), a.VariantId).DiscountAmount);
    }
}
