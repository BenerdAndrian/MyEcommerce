using System.Text.Json;
using backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace backend.Tests.Workflows;

// s14 audit: xóa bản ghi đã có lịch sử (đơn, tồn, giỏ) trước đây trả 500 (lỗi khóa ngoại). Nay 409 + hướng dẫn,
// dữ liệu không đổi. DELETE rank trước đây trả 204 mà không xóa gì.
public class DeletionGuardTests
{
    private const int AdminId = 1;
    private const int CustomerId = 3;

    public static TheoryData<string> InUseDeletes => new()
    {
        // "option": từ s15e O1 bỏ option được khi tổ hợp variant còn khác nhau (409 khi trùng: CatalogAdminWorkflowTests)
        "variant", "product", "optionValue", "category", "warehouse"
    };

    [Theory]
    [MemberData(nameof(InUseDeletes))]
    public async Task Deleting_a_record_that_has_history_returns_409_and_keeps_the_data(string target)
    {
        await using var app = new AppHarness();
        int productId, optionValueId, optionId, categoryId;
        await using (var db = app.CreateDbContext())
        {
            // Seed: variant 1 có đơn hàng, tồn kho, giỏ hàng; khách 3 có đơn; kho 1 có tồn
            Assert.True(await db.OrderItems.AnyAsync(x => x.ProductVariantID == 1));
            productId = (await db.Set<ProductVariants>().SingleAsync(x => x.Id == 1)).ProductID;
            optionValueId = (await db.Set<ProductVariantValue>().FirstAsync(x => x.ProductVariantID == 1)).OptionValueID;
            optionId = (await db.Set<OptionValue>().SingleAsync(x => x.Id == optionValueId)).ProductOptionID;
            categoryId = (await db.Set<ef.Product>().SingleAsync(x => x.Id == productId)).CategoryID;
        }

        app.ActAs(AdminId, "Admin");
        Func<IServiceProvider, Task> delete = target switch
        {
            "variant" => sp => sp.GetRequiredService<IProductVariantService>().DeleteAsync(1),
            "product" => sp => sp.GetRequiredService<IProductService>().DeleteProductById(productId),
            "optionValue" => sp => sp.GetRequiredService<IOptionValueService>().DeleteAsync(optionValueId),
            "option" => sp => sp.GetRequiredService<IProductOptionService>().DeleteProductOption(optionId),
            "category" => sp => sp.GetRequiredService<ICategoryService>().DeleteCategoryById(categoryId),
            "warehouse" => sp => sp.GetRequiredService<IWarehouseService>().DeleteAsync(1),
            _ => throw new ArgumentOutOfRangeException(nameof(target))
        };

        var error = await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(delete));
        Assert.Contains("không thể xóa", error.Message);

        await using (var db = app.CreateDbContext())
        {
            Assert.True(await db.Set<ProductVariants>().AnyAsync(x => x.Id == 1));
            Assert.True(await db.Set<ef.Product>().AnyAsync(x => x.Id == productId));
            Assert.True(await db.Set<OptionValue>().AnyAsync(x => x.Id == optionValueId));
            Assert.True(await db.Users.AnyAsync(x => x.Id == CustomerId));
            Assert.True(await db.Set<Warehouse>().AnyAsync(x => x.Id == 1));
            Assert.True(await db.OrderItems.AnyAsync(x => x.ProductVariantID == 1));
            Assert.True(await db.Set<es.Stock>().AnyAsync(x => x.ProductVariantID == 1));
        }
    }

    [Fact]
    public async Task Deleting_an_unused_category_still_works()
    {
        await using var app = new AppHarness();
        int categoryId;
        await using (var db = app.CreateDbContext())
        {
            var category = new es.Category { CategoryName = "Tạm", CategoryDescription = "test" };
            db.Add(category);
            await db.SaveChangesAsync();
            categoryId = category.Id;
        }

        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<ICategoryService>().DeleteCategoryById(categoryId));

        await using (var db = app.CreateDbContext())
            Assert.False(await db.Set<es.Category>().AnyAsync(x => x.Id == categoryId));
    }

    [Fact]
    public async Task Rank_delete_removes_an_unused_rank_and_refuses_one_with_history_or_used_by_a_promotion_rule()
    {
        await using var app = new AppHarness();
        int unused, held, inRule;
        await using (var db = app.CreateDbContext())
        {
            var ranks = new[]
            {
                new es.Rank { RankName = "Unused", RequiredPoints = 900_001, IsActive = true },
                new es.Rank { RankName = "Held", RequiredPoints = 900_002, IsActive = true },
                new es.Rank { RankName = "InRule", RequiredPoints = 900_003, IsActive = true }
            };
            db.AddRange(ranks);
            await db.SaveChangesAsync();
            (unused, held, inRule) = (ranks[0].Id, ranks[1].Id, ranks[2].Id);

            db.Add(new es.UserRank { UserId = CustomerId, RankId = held, CurrentPoints = 0, ExpiredAt = DateTime.UtcNow.AddDays(-1) });
            var promotion = new es.Promotion
            {
                PromotionCode = "RANKRULE",
                PromotionName = "Rank rule",
                IsActive = false,
                StartedAt = DateTime.UtcNow.AddDays(-1)
            };
            db.Add(promotion);
            await db.SaveChangesAsync();
            db.Add(new es.PromotionRule
            {
                PromotionId = promotion.Id,
                PromotionRuleType = PromotionRuleType.UserRank,
                PromotionOperator = PromotionOperator.Equal,
                Value = inRule.ToString(System.Globalization.CultureInfo.InvariantCulture)
            });
            await db.SaveChangesAsync();
        }

        app.ActAs(AdminId, "Admin");
        IRankService Ranks(IServiceProvider sp) => sp.GetRequiredService<IRankService>();

        await app.RunAsync(sp => Ranks(sp).DeleteRank(unused));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Ranks(sp).DeleteRank(held)));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => Ranks(sp).DeleteRank(inRule)));

        await using (var db = app.CreateDbContext())
        {
            Assert.False(await db.Set<es.Rank>().AnyAsync(x => x.Id == unused));
            Assert.True(await db.Set<es.Rank>().AnyAsync(x => x.Id == held));
            Assert.True(await db.Set<es.Rank>().AnyAsync(x => x.Id == inRule));
        }
    }

    [Theory]
    [InlineData("SQLite Error 19: 'FOREIGN KEY constraint failed'.", "đang được sử dụng", 409)]
    [InlineData("SQLite Error 19: 'UNIQUE constraint failed: Brands.BrandName'.", "đã tồn tại", 409)]
    // s15c: trường API cho bỏ trống nhưng cột NOT NULL → 400 "thiếu dữ liệu" (lưới an toàn; service vẫn phải kiểm)
    [InlineData("SQLite Error 19: 'NOT NULL constraint failed: Campaigns.Description'.", "Thiếu dữ liệu bắt buộc", 400)]
    public async Task Constraint_violations_that_reach_the_middleware_return_4xx_without_internal_details(string providerMessage, string expected, int status)
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var exception = new DbUpdateException("An error occurred while saving the entity changes.", new Exception(providerMessage));

        await new ExceptionMiddleware(_ => throw exception, NullLogger<ExceptionMiddleware>.Instance).InvokeAsync(context);

        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync();
        Assert.Equal(status, context.Response.StatusCode);
        Assert.Contains(expected, JsonDocument.Parse(body).RootElement.GetProperty("message").GetString());
        Assert.DoesNotContain("SQLite", body);
    }
}
