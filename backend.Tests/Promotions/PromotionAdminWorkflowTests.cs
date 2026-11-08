using backend.Tests.Infrastructure;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Promotions;

// CRUD admin của PromotionService (s15d, coverage 54 %): sửa phải lưu thật (rule/reward/target thay hết),
// chi tiết trả rule/reward/target, quà tặng suy ProductId từ variant, reward giảm phí ship phải có giá trị,
// giới hạn lượt / xóa tính cả lượt đang giữ chỗ (Reserve), vòng đời activate/deactivate.
public class PromotionAdminWorkflowTests
{
    private static AppHarness NewApp()
    {
        var app = new AppHarness();
        app.ActAs(1, "Admin");
        return app;
    }

    private static CreatePromotionDto Promo(string code) => new()
    {
        PromotionCode = code,
        PromotionName = "Admin " + code,
        IsActive = true,
        Priority = 1,
        StartedAt = DateTime.UtcNow.AddDays(-1),
        EndedAt = DateTime.UtcNow.AddDays(3),
        UsageLimit = 10,
        PromotionTargets = [new() { ProductVariantId = 1 }],
        PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.DiscountFixedPrice, Value = 1000 }]
    };

    private static Task<PromotionResponseDto> CreateAsync(AppHarness app, CreatePromotionDto dto) =>
        app.RunAsync(sp => sp.GetRequiredService<IPromotionService>().CreatePromotion(dto));

    private static Task<T> Svc<T>(AppHarness app, Func<IPromotionService, Task<T>> call) =>
        app.RunAsync(sp => call(sp.GetRequiredService<IPromotionService>()));

    private static Task Svc(AppHarness app, Func<IPromotionService, Task> call) =>
        app.RunAsync(sp => call(sp.GetRequiredService<IPromotionService>()));

    private static async Task SetCountersAsync(AppHarness app, int id, int used, int reserved)
    {
        await using var db = app.CreateDbContext();
        var p = await db.Set<Promotion>().SingleAsync(x => x.Id == id);
        p.UsedCount = used;
        p.Reserve = reserved;
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Update_persists_fields_and_replaces_rules_rewards_and_targets()
    {
        await using var app = NewApp();
        var created = await CreateAsync(app, Promo("UPD"));

        var update = new UpdatePromotionDto
        {
            PromotionCode = " upd2 ",
            PromotionName = "Đã sửa",
            Description = "mô tả mới",
            Priority = 7,
            IsStackable = true,
            IsActive = false,
            UsageLimit = 50,
            StartedAt = DateTime.UtcNow.AddDays(-2),
            EndedAt = DateTime.UtcNow.AddDays(10),
            LogicalOperator = RuleLogicalOperator.Or,
            PromotionRules =
            [
                new() { PromotionRuleType = PromotionRuleType.OrderSubTotal, PromotionOperator = PromotionOperator.GreaterThanOrEqual, Value = 5000 },
                new() { PromotionRuleType = PromotionRuleType.Quantity, PromotionOperator = PromotionOperator.GreaterThanOrEqual, Value = 2 }
            ],
            PromotionTargets = [new() { ProductId = 1 }, new() { CategoryId = 1 }],
            PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.DiscountPercentage, RewardApplicationScope = RewardApplicationScope.PerUnit, Value = 15, MaxDiscountAmount = 20000 }]
        };
        await Svc(app, s => s.UpdatePromotion(created.PromotionId, update));

        await using (var db = app.CreateDbContext())
        {
            var p = await db.Set<Promotion>().AsNoTracking()
                .Include(x => x.PromotionRules).Include(x => x.PromotionRewards).Include(x => x.PromotionTargets)
                .SingleAsync(x => x.Id == created.PromotionId);
            Assert.Equal("UPD2", p.PromotionCode);
            Assert.Equal("Đã sửa", p.PromotionName);
            Assert.Equal(7, p.Priority);
            Assert.True(p.IsStackable);
            Assert.False(p.IsActive);
            Assert.Equal(50, p.UsageLimit);
            Assert.Equal(RuleLogicalOperator.Or, p.RuleLogicalOperator);
            Assert.NotNull(p.UpdatedAt);
            Assert.Equal(2, p.PromotionRules.Count);
            Assert.Equal(PromotionRewardTypes.DiscountPercentage, Assert.Single(p.PromotionRewards).PromotionRewardTypes);
            Assert.Equal([PromotionTargetType.Product, PromotionTargetType.Category], p.PromotionTargets.Select(x => x.TargetType).OrderBy(x => x));
            // Không còn dòng mồ côi của lần trước
            Assert.Equal(1, await db.Set<PromotionReward>().CountAsync());
            Assert.Equal(2, await db.Set<PromotionTarget>().CountAsync());
        }

        var detail = await Svc(app, s => s.GetPromotionById(created.PromotionId));
        Assert.Equal(2, detail.PromotionRules.Count);
        // Phạm vi áp thưởng trả về để màn sửa giữ đúng (trước đây thiếu → sửa lại thành "trên tổng")
        Assert.Equal(RewardApplicationScope.PerUnit, Assert.Single(detail.PromotionRewards).RewardApplicationScope);
        Assert.Equal(2, detail.PromotionTargets.Count);
        Assert.Contains(detail.PromotionTargets, x => x.ProductName != null);
    }

    [Fact]
    public async Task Gift_reward_takes_product_from_variant_and_unknown_variant_is_rejected()
    {
        await using var app = NewApp();
        int productId;
        await using (var db = app.CreateDbContext())
            productId = await db.Set<ProductVariants>().Where(x => x.Id == 3).Select(x => x.ProductID).SingleAsync();

        var gift = Promo("GIFT");
        gift.PromotionRules = null;   // client gửi null = không có điều kiện
        gift.PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.Gifting, ProductVariantId = 3, Quantity = 1 }];
        var created = await CreateAsync(app, gift);

        await using (var db = app.CreateDbContext())
        {
            var reward = await db.Set<PromotionReward>().SingleAsync(x => x.PromotionId == created.PromotionId);
            Assert.Equal(productId, reward.ProductId);
            Assert.Equal(3, reward.ProductVariantId);
        }

        var unknown = Promo("GIFTX");
        unknown.PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.Gifting, ProductVariantId = 999999, Quantity = 1 }];
        await Assert.ThrowsAsync<BadRequestException>(() => CreateAsync(app, unknown));

        var mismatch = Promo("GIFTM");
        mismatch.PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.Gifting, ProductVariantId = 3, ProductId = productId + 1000, Quantity = 1 }];
        await Assert.ThrowsAsync<BadRequestException>(() => CreateAsync(app, mismatch));
    }

    [Theory]
    [InlineData(PromotionRewardTypes.DiscountFixedPriceOnShipping, null)]
    [InlineData(PromotionRewardTypes.DiscountFixedPriceOnShipping, 0)]
    [InlineData(PromotionRewardTypes.DiscountPercentageOnShipping, null)]
    [InlineData(PromotionRewardTypes.DiscountPercentageOnShipping, 101)]
    public async Task Shipping_discount_rewards_need_a_valid_value(PromotionRewardTypes type, int? value)
    {
        await using var app = NewApp();
        var dto = Promo("SHIP");
        dto.PromotionRewards = [new() { PromotionRewardTypes = type, Value = value }];
        await Assert.ThrowsAsync<BadRequestException>(() => CreateAsync(app, dto));
    }

    [Fact]
    public async Task Shipping_discount_reward_with_value_is_accepted()
    {
        await using var app = NewApp();
        var dto = Promo("SHIPOK");
        dto.PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.DiscountPercentageOnShipping, Value = 50, MaxDiscountAmount = 15000 }];
        var created = await CreateAsync(app, dto);
        Assert.True(created.PromotionId > 0);
    }

    [Fact]
    public async Task Create_rejects_duplicates_and_invalid_time_windows()
    {
        await using var app = NewApp();
        await CreateAsync(app, Promo("DUP"));

        var sameCode = Promo(" dup ");
        sameCode.PromotionName = "Khác";
        await Assert.ThrowsAsync<ConflictException>(() => CreateAsync(app, sameCode));

        var sameName = Promo("DUP2");
        sameName.PromotionName = "Admin DUP";
        await Assert.ThrowsAsync<ConflictException>(() => CreateAsync(app, sameName));

        var unlimitedWithEnd = Promo("T1");
        unlimitedWithEnd.IsUnlimitedValidationTime = true;
        await Assert.ThrowsAsync<BadRequestException>(() => CreateAsync(app, unlimitedWithEnd));

        var noEnd = Promo("T2");
        noEnd.EndedAt = null;
        await Assert.ThrowsAsync<BadRequestException>(() => CreateAsync(app, noEnd));

        var reversed = Promo("T3");
        reversed.EndedAt = reversed.StartedAt.AddMinutes(-1);
        await Assert.ThrowsAsync<BadRequestException>(() => CreateAsync(app, reversed));

        var twoTargetsInOne = Promo("T4");
        twoTargetsInOne.PromotionTargets = [new() { ProductId = 1, CategoryId = 1 }];
        await Assert.ThrowsAsync<BadRequestException>(() => CreateAsync(app, twoTargetsInOne));

        var noReward = Promo("T5");
        noReward.PromotionRewards = [];
        await Assert.ThrowsAsync<BadRequestException>(() => CreateAsync(app, noReward));

        var twoRulesNoOperator = Promo("T6");
        twoRulesNoOperator.PromotionRules =
        [
            new() { PromotionRuleType = PromotionRuleType.OrderSubTotal, PromotionOperator = PromotionOperator.GreaterThan, Value = 1 },
            new() { PromotionRuleType = PromotionRuleType.OrderSubTotal, PromotionOperator = PromotionOperator.LessThan, Value = 9 }
        ];
        await Assert.ThrowsAsync<BadRequestException>(() => CreateAsync(app, twoRulesNoOperator));
    }

    [Fact]
    public async Task Usage_limit_and_delete_count_reserved_uses()
    {
        await using var app = NewApp();
        var created = await CreateAsync(app, Promo("RES"));
        await SetCountersAsync(app, created.PromotionId, used: 2, reserved: 3);

        var update = new UpdatePromotionDto
        {
            PromotionCode = "RES",
            PromotionName = "Admin RES",
            Priority = 1,
            IsActive = true,
            UsageLimit = 4,   // < 2 đã dùng + 3 đang giữ chỗ
            StartedAt = DateTime.UtcNow.AddDays(-1),
            EndedAt = DateTime.UtcNow.AddDays(3),
            PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.DiscountFixedPrice, Value = 1000 }]
        };
        await Assert.ThrowsAsync<BadRequestException>(() => Svc(app, s => s.UpdatePromotion(created.PromotionId, update)));
        update.UsageLimit = 5;
        await Svc(app, s => s.UpdatePromotion(created.PromotionId, update));

        // Chỉ có lượt giữ chỗ (đơn chưa xong) cũng không được xóa
        await SetCountersAsync(app, created.PromotionId, used: 0, reserved: 1);
        await Assert.ThrowsAsync<BadRequestException>(() => Svc(app, s => s.DeletePromotion(created.PromotionId)));

        await SetCountersAsync(app, created.PromotionId, used: 0, reserved: 0);
        await Svc(app, s => s.DeletePromotion(created.PromotionId));
        await Assert.ThrowsAsync<NotFoundException>(() => Svc(app, s => s.GetPromotionById(created.PromotionId)));
        await using (var db = app.CreateDbContext())
        {
            Assert.False(await db.Set<PromotionReward>().AnyAsync());   // con bị xóa kèm, không mồ côi
            Assert.False(await db.Set<PromotionTarget>().AnyAsync());
        }
        await Assert.ThrowsAsync<NotFoundException>(() => Svc(app, s => s.DeletePromotion(created.PromotionId)));
    }

    [Fact]
    public async Task Promotion_with_codes_cannot_be_deleted()
    {
        await using var app = NewApp();
        var dto = Promo("CODES");
        dto.IsUserAppliedPromotion = true;
        var created = await CreateAsync(app, dto);
        await app.RunAsync(sp => sp.GetRequiredService<ICouponService>().CreateCoupon(new CreateCouponDto
        {
            PromotionId = created.PromotionId,
            Code = "CODES1",
            UsageLimit = 5,
            StartedAt = dto.StartedAt,
            EndedAt = dto.EndedAt
        }));

        await Assert.ThrowsAsync<ConflictException>(() => Svc(app, s => s.DeletePromotion(created.PromotionId)));
        Assert.NotNull(await Svc(app, s => s.GetPromotionById(created.PromotionId)));
    }

    [Fact]
    public async Task Codes_belong_only_to_code_only_promotions_and_a_code_only_promotion_without_codes_is_flagged()
    {
        await using var app = NewApp();
        // Khuyến mãi tự áp dụng: ai đủ điều kiện cũng được hưởng → voucher / coupon vô nghĩa → 400
        var auto = Promo("AUTO1");
        var autoCreated = await CreateAsync(app, auto);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => sp.GetRequiredService<ICouponService>().CreateCoupon(new CreateCouponDto
            { PromotionId = autoCreated.PromotionId, Code = "AUTO1C", UsageLimit = 5, StartedAt = auto.StartedAt, EndedAt = auto.EndedAt })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => sp.GetRequiredService<IVoucherService>().CreateVoucher(new CreateVoucherDto
            { PromotionId = autoCreated.PromotionId, VoucherName = "Auto voucher", VoucherCode = "AUTO1V", StartedAt = auto.StartedAt, EndedAt = auto.EndedAt })));
        Assert.False((await Svc(app, s => s.GetPromotionById(autoCreated.PromotionId))).NeedsActiveCode);

        // Khuyến mãi cần mã mà chưa có mã nào → cảnh báo (chi tiết + danh sách); có coupon còn dùng được → hết cảnh báo
        var coded = Promo("CODED1");
        coded.IsUserAppliedPromotion = true;
        var codedCreated = await CreateAsync(app, coded);
        Assert.True((await Svc(app, s => s.GetPromotionById(codedCreated.PromotionId))).NeedsActiveCode);
        var listed = await Svc(app, s => s.GetAllPromotions(new QueryPromotionDto { PageSize = 100 }));
        Assert.True(listed.Items.Single(x => x.PromotionId == codedCreated.PromotionId).NeedsActiveCode);
        Assert.False(listed.Items.Single(x => x.PromotionId == autoCreated.PromotionId).NeedsActiveCode);
        await app.RunAsync(sp => sp.GetRequiredService<ICouponService>().CreateCoupon(new CreateCouponDto
            { PromotionId = codedCreated.PromotionId, Code = "CODED1C", UsageLimit = 5, StartedAt = coded.StartedAt, EndedAt = coded.EndedAt }));
        Assert.False((await Svc(app, s => s.GetPromotionById(codedCreated.PromotionId))).NeedsActiveCode);
        listed = await Svc(app, s => s.GetAllPromotions(new QueryPromotionDto { PageSize = 100 }));
        Assert.False(listed.Items.Single(x => x.PromotionId == codedCreated.PromotionId).NeedsActiveCode);
    }

    [Fact]
    public async Task Activate_and_deactivate_follow_state_limits_and_expiry()
    {
        await using var app = NewApp();
        var created = await CreateAsync(app, Promo("ACT"));
        var id = created.PromotionId;

        await Assert.ThrowsAsync<BadRequestException>(() => Svc(app, s => s.ActivatePromotion(id)));   // đang active
        await Svc(app, s => s.DeactivatePromotion(id));
        await Assert.ThrowsAsync<BadRequestException>(() => Svc(app, s => s.DeactivatePromotion(id)));

        await SetCountersAsync(app, id, used: 10, reserved: 0);   // hết lượt
        await Assert.ThrowsAsync<BadRequestException>(() => Svc(app, s => s.ActivatePromotion(id)));

        await SetCountersAsync(app, id, used: 0, reserved: 0);
        await using (var db = app.CreateDbContext())
        {
            var p = await db.Set<Promotion>().SingleAsync(x => x.Id == id);
            p.EndedAt = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<BadRequestException>(() => Svc(app, s => s.ActivatePromotion(id)));   // hết hạn

        await using (var db = app.CreateDbContext())
        {
            var p = await db.Set<Promotion>().SingleAsync(x => x.Id == id);
            p.EndedAt = DateTime.UtcNow.AddDays(1);
            await db.SaveChangesAsync();
        }
        await Svc(app, s => s.ActivatePromotion(id));
        await using (var db = app.CreateDbContext())
            Assert.True(await db.Set<Promotion>().Where(x => x.Id == id).Select(x => x.IsActive).SingleAsync());

        await Assert.ThrowsAsync<NotFoundException>(() => Svc(app, s => s.ActivatePromotion(999999)));
        await Assert.ThrowsAsync<BadRequestException>(() => Svc(app, s => s.ActivatePromotion(0)));
    }

    [Fact]
    public async Task List_validates_paging_and_related_lists_need_an_existing_promotion()
    {
        await using var app = NewApp();
        var created = await CreateAsync(app, Promo("LIST"));

        var page = await Svc(app, s => s.GetAllPromotions(new QueryPromotionDto { PageSize = 1, SortBy = "PromotionCode" }));
        Assert.Single(page.Items);
        await Assert.ThrowsAsync<BadRequestException>(() => Svc(app, s => s.GetAllPromotions(new QueryPromotionDto { SortBy = "Hack" })));
        await Assert.ThrowsAsync<BadRequestException>(() => Svc(app, s => s.GetAllPromotions(new QueryPromotionDto { PageSize = 101 })));

        Assert.Empty(await Svc(app, s => s.GetPromotionOrders(created.PromotionId)));
        Assert.Empty(await Svc(app, s => s.GetPromotionVouchers(created.PromotionId)));
        Assert.Empty(await Svc(app, s => s.GetPromotionCoupons(created.PromotionId)));
        await Assert.ThrowsAsync<NotFoundException>(() => Svc(app, s => s.GetPromotionCoupons(999999)));
    }
}
