using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Rank + Tag (s15e coverage: RankService 28 %, TagService 57 %): CRUD, trùng → 409, guard xóa (đã gán user / đang dùng
// trong điều kiện khuyến mãi / tag đang gắn sản phẩm), vòng đời bật/tắt, khách chỉ thấy tag bật + sản phẩm đang bán.
public class RankAndTagWorkflowTests
{
    private const int CustomerId = 3;

    private static AppHarness NewApp()
    {
        var app = new AppHarness();
        app.ActAs(1, "Admin");
        return app;
    }

    private static IRankService Ranks(IServiceProvider sp) => sp.GetRequiredService<IRankService>();
    private static ITagService Tags(IServiceProvider sp) => sp.GetRequiredService<ITagService>();

    [Fact]
    public async Task Rank_crud_validates_and_detects_duplicates()
    {
        await using var app = NewApp();
        var gold = await app.RunAsync(sp => Ranks(sp).CreateRank(new CreateRankDto { RankName = "Vàng test", RequiredPoints = 1000, ExpirationDays = 365 }));
        Assert.True(gold.IsActive);

        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Ranks(sp).CreateRank(new CreateRankDto { RankName = "Vàng test", RequiredPoints = 1 })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Ranks(sp).CreateRank(new CreateRankDto { RankName = " ", RequiredPoints = 1 })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Ranks(sp).CreateRank(new CreateRankDto { RankName = "Âm", RequiredPoints = -1 })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Ranks(sp).CreateRank(new CreateRankDto { RankName = "Hạn 0", RequiredPoints = 1, ExpirationDays = 0 })));

        var silver = await app.RunAsync(sp => Ranks(sp).CreateRank(new CreateRankDto { RankName = "Bạc test", RequiredPoints = 500 }));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Ranks(sp).UpdateRank(silver.RankId, new UpdateRankDto { RankName = "Vàng test", RequiredPoints = 500 })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Ranks(sp).UpdateRank(silver.RankId, new UpdateRankDto { RankName = "Bạc test", RequiredPoints = -5 })));
        var updated = await app.RunAsync(sp => Ranks(sp).UpdateRank(silver.RankId, new UpdateRankDto { RankName = "Bạc test", RequiredPoints = 600, ExpirationDays = 30 }));
        Assert.Equal((600, (int?)30), (updated.RequiredPoints, updated.ExpirationDays));
        Assert.Equal(600, (await app.RunAsync(sp => Ranks(sp).GetRankById(silver.RankId))).RequiredPoints);
        Assert.Contains(await app.RunAsync(sp => Ranks(sp).GetAllRanks()), x => x.RankId == gold.RankId);
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Ranks(sp).UpdateRank(999999, new UpdateRankDto { RankName = "x" })));

        // Bật / tắt
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Ranks(sp).ActivateRank(gold.RankId)));
        await app.RunAsync(sp => Ranks(sp).DeactivateRank(gold.RankId));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Ranks(sp).DeactivateRank(gold.RankId)));
        await app.RunAsync(sp => Ranks(sp).ActivateRank(gold.RankId));
        Assert.True((await app.RunAsync(sp => Ranks(sp).GetRankById(gold.RankId))).IsActive);
    }

    [Fact]
    public async Task Rank_in_use_by_a_user_or_a_promotion_rule_cannot_be_deleted()
    {
        await using var app = NewApp();
        var assigned = await app.RunAsync(sp => Ranks(sp).CreateRank(new CreateRankDto { RankName = "Đã gán", RequiredPoints = 2000 }));
        var inPromotion = await app.RunAsync(sp => Ranks(sp).CreateRank(new CreateRankDto { RankName = "Trong KM", RequiredPoints = 3000 }));
        var unused = await app.RunAsync(sp => Ranks(sp).CreateRank(new CreateRankDto { RankName = "Chưa dùng", RequiredPoints = 4000 }));

        await using (var db = app.CreateDbContext())
        {
            foreach (var current in await db.Set<es.UserRank>().Where(x => x.UserId == CustomerId && x.ExpiredAt == null).ToListAsync())
                current.ExpiredAt = DateTime.UtcNow;
            db.Set<es.UserRank>().Add(new es.UserRank { UserId = CustomerId, RankId = assigned.RankId, CurrentPoints = 2100 });
            await db.SaveChangesAsync();
        }

        await app.RunAsync(sp => sp.GetRequiredService<IPromotionService>().CreatePromotion(new CreatePromotionDto
        {
            PromotionCode = "RANKKM", PromotionName = "Theo hạng", IsActive = true, Priority = 1,
            StartedAt = DateTime.UtcNow.AddDays(-1), EndedAt = DateTime.UtcNow.AddDays(1),
            PromotionRules = [new() { PromotionRuleType = PromotionRuleType.UserRank, PromotionOperator = PromotionOperator.GreaterThanOrEqual, Value = inPromotion.RankId }],
            PromotionRewards = [new() { PromotionRewardTypes = PromotionRewardTypes.DiscountFixedPrice, RewardApplicationScope = RewardApplicationScope.Total, Value = 1000 }]
        }));

        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Ranks(sp).DeleteRank(assigned.RankId)));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Ranks(sp).DeleteRank(inPromotion.RankId)));
        await app.RunAsync(sp => Ranks(sp).DeleteRank(unused.RankId));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Ranks(sp).GetRankById(unused.RankId)));

        // Hạng hiện tại + danh sách user của hạng
        Assert.Equal(assigned.RankId, (await app.RunAsync(sp => Ranks(sp).GetCurrentUserRank(CustomerId))).RankId);
        Assert.Contains(await app.RunAsync(sp => Ranks(sp).GetUsersByRankId(assigned.RankId)), x => x.UserID == CustomerId);
        Assert.Contains(await app.RunAsync(sp => Ranks(sp).GetAllUserRanks()), x => x.UserId == CustomerId && x.RankId == assigned.RankId);
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Ranks(sp).GetCurrentUserRank(2)));   // user chưa có hạng
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Ranks(sp).GetUsersByRankId(999999)));
    }

    [Fact]
    public async Task Tag_crud_rejects_duplicates_on_create_and_update()
    {
        await using var app = NewApp();
        await app.RunAsync(sp => Tags(sp).CreateTag(new CreateTagDto { TagCode = "new", Title = "Mới", Description = "d", Slug = "moi" }));
        await app.RunAsync(sp => Tags(sp).CreateTag(new CreateTagDto { TagCode = "sale", Title = "Giảm giá", Description = "d", Slug = "giam-gia" }));
        var all = (await app.RunAsync(sp => Tags(sp).GetAllTags())).ToList();
        var sale = all.Single(x => x.TagCode == "sale");
        Assert.All(all, x => Assert.True(x.IsActive));   // tag mới đang bật (trước mặc định tắt → vô hình với khách)

        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Tags(sp).CreateTag(new CreateTagDto { TagCode = "x", Title = "X", Description = "d", Slug = "moi" })));
        // Sửa sang slug / mã của tag khác → 409 (trước tạo bản trùng)
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Tags(sp).UpdateTag(sale.TagId, new UpdateTagDto { TagCode = "sale", Title = "Giảm giá", Description = "d", Slug = "moi" })));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Tags(sp).UpdateTag(sale.TagId, new UpdateTagDto { TagCode = "new", Title = "Giảm giá", Description = "d", Slug = "giam-gia" })));
        await app.RunAsync(sp => Tags(sp).UpdateTag(sale.TagId, new UpdateTagDto { TagCode = "sale", Title = "Siêu giảm giá", Description = "mới", Slug = "giam-gia" }));
        var detail = await app.RunAsync(sp => Tags(sp).GetTagById(sale.TagId));
        Assert.Equal("Siêu giảm giá", detail.Title);
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Tags(sp).UpdateTag(999999, new UpdateTagDto { TagCode = "z", Description = "d", Slug = "z" })));

        // Gắn / gỡ sản phẩm
        await app.RunAsync(sp => Tags(sp).AddTagToProduct(1, sale.TagId));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Tags(sp).AddTagToProduct(1, sale.TagId)));
        Assert.Contains(await app.RunAsync(sp => Tags(sp).GetTagsByProductId(1)), x => x.TagId == sale.TagId);
        await app.RunAsync(sp => Tags(sp).RemoveTagFromProduct(1, sale.TagId));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Tags(sp).RemoveTagFromProduct(1, sale.TagId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Tags(sp).AddTagToProduct(999999, sale.TagId)));

        await app.RunAsync(sp => Tags(sp).DeleteTag(sale.TagId));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Tags(sp).GetTagById(sale.TagId)));
    }

    [Fact]
    public async Task Customers_see_only_active_tags_and_sellable_products_in_a_tag()
    {
        await using var app = NewApp();
        await app.RunAsync(sp => Tags(sp).CreateTag(new CreateTagDto { TagCode = "hot", Title = "Bán chạy", Description = "d", Slug = "hot" }));
        await app.RunAsync(sp => Tags(sp).CreateTag(new CreateTagDto { TagCode = "off", Title = "Tắt", Description = "d", Slug = "off" }));
        var all = (await app.RunAsync(sp => Tags(sp).GetAllTags())).ToList();
        var hot = all.Single(x => x.TagCode == "hot");
        var off = all.Single(x => x.TagCode == "off");
        if (off.IsActive)
            await app.RunAsync(sp => Tags(sp).DeactivateTag(off.TagId));
        if (!hot.IsActive)
            await app.RunAsync(sp => Tags(sp).ActivateTag(hot.TagId));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Tags(sp).DeactivateTag(off.TagId)));

        var hidden = await app.RunAsync(sp => sp.GetRequiredService<IProductService>().CreateProduct(new CreateProductDto
            { ProductName = "Ẩn trong tag", Description = "d", CategoryID = 1, Price = 1000, IsActive = false }));
        await app.RunAsync(sp => Tags(sp).AddTagToProduct(1, hot.TagId));
        await app.RunAsync(sp => Tags(sp).AddTagToProduct(hidden.ProductID, hot.TagId));
        Assert.Equal(2, (await app.RunAsync(sp => Tags(sp).GetTagById(hot.TagId))).Products.Count);   // Admin thấy hết

        app.ActAs(CustomerId, "Customer");
        var publicTags = await app.RunAsync(sp => Tags(sp).GetAllTags());
        Assert.DoesNotContain(publicTags, x => x.TagId == off.TagId);
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Tags(sp).GetTagById(off.TagId)));
        var product = Assert.Single((await app.RunAsync(sp => Tags(sp).GetTagById(hot.TagId))).Products);
        Assert.Equal(1, product.ProductId);
    }
}
