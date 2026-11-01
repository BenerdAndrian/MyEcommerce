using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace backend.Tests.Workflows;

// Phạm vi hàng được đổi sang (user 2026-11-01): shop chọn cùng sản phẩm / cùng danh mục / bất kỳ (AfterSales.ExchangeScope)
public class ExchangeScopeTests
{
    [Theory]
    [InlineData(ExchangeScope.SameProduct, 1, 10, 1, 10, true)]
    [InlineData(ExchangeScope.SameProduct, 1, 10, 2, 10, false)]
    [InlineData(ExchangeScope.SameCategory, 1, 10, 2, 10, true)]
    [InlineData(ExchangeScope.SameCategory, 1, 10, 2, 11, false)]
    [InlineData(ExchangeScope.AnyProduct, 1, 10, 2, 11, true)]
    public void Scope_decides_which_replacements_are_allowed(ExchangeScope scope, int fromProduct, int fromCategory, int toProduct, int toCategory, bool allowed) =>
        Assert.Equal(allowed, ExchangeScopeRules.Allows(scope, fromProduct, fromCategory, toProduct, toCategory));

    [Theory]
    [InlineData(2, ExchangeScope.AnyProduct)]
    [InlineData(1, ExchangeScope.SameCategory)]
    [InlineData(7, ExchangeScope.SameProduct)]   // giá trị lạ → hẹp nhất
    public void Unknown_setting_falls_back_to_the_narrowest_scope(int value, ExchangeScope expected) =>
        Assert.Equal(expected, ExchangeScopeRules.FromSetting(value));

    [Fact]
    public async Task Exchange_request_follows_the_shop_scope_setting()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        int fromProduct, toProduct;
        await using (var db = app.CreateDbContext())
        {
            fromProduct = (await db.Set<ProductVariants>().AsNoTracking().SingleAsync(x => x.Id == 1)).ProductID;
            toProduct = (await db.Set<ProductVariants>().AsNoTracking().SingleAsync(x => x.Id == 3)).ProductID;
        }
        Assert.NotEqual(fromProduct, toProduct);   // variant 3 = sản phẩm khác

        // Cùng sản phẩm: đổi sang sản phẩm khác bị từ chối
        await SetScopeAsync(app, 0);
        Assert.Contains("cùng sản phẩm", (await Assert.ThrowsAsync<BadRequestException>(() => RequestAsync(app, orderId))).Message);

        // Cùng danh mục: khác danh mục bị từ chối, chuyển về cùng danh mục thì được
        await SetScopeAsync(app, 1);
        await MoveToCategoryOfAsync(app, toProduct, fromProduct, same: false);
        Assert.Contains("cùng danh mục", (await Assert.ThrowsAsync<BadRequestException>(() => RequestAsync(app, orderId))).Message);
        await MoveToCategoryOfAsync(app, toProduct, fromProduct, same: true);
        Assert.True(await RequestAsync(app, orderId) > 0);
    }

    [Fact]
    public async Task Default_scope_allows_any_product()
    {
        var (app, orderId) = await AfterSaleRefundWorkflowTests.DeliveredVnPayOrderAsync();
        await using var _ = app;
        Assert.True(await RequestAsync(app, orderId) > 0);
    }

    private static async Task<int> RequestAsync(AppHarness app, int orderId) =>
        await AfterSaleLogisticsWorkflowTests.CreateExchangeAsync(app, orderId, toVariant: 3);

    private static async Task SetScopeAsync(AppHarness app, int value)
    {
        await using var db = app.CreateDbContext();
        var row = await db.Set<BusinessSetting>().SingleOrDefaultAsync(x => x.Key == BusinessSettingKeys.AfterSalesExchangeScope);
        if (row is null)
            db.Set<BusinessSetting>().Add(new() { Key = BusinessSettingKeys.AfterSalesExchangeScope, Value = value.ToString(), UpdatedAt = DateTime.UtcNow });
        else
            row.Value = value.ToString();
        await db.SaveChangesAsync();
    }

    // same: đưa sản phẩm vào đúng danh mục của sản phẩm gốc; ngược lại sang một danh mục khác
    private static async Task MoveToCategoryOfAsync(AppHarness app, int productId, int referenceProductId, bool same)
    {
        await using var db = app.CreateDbContext();
        var reference = await db.Set<ef.Product>().AsNoTracking().SingleAsync(x => x.Id == referenceProductId);
        var product = await db.Set<ef.Product>().SingleAsync(x => x.Id == productId);
        product.CategoryID = same
            ? reference.CategoryID
            : await db.Set<es.Category>().Where(x => x.Id != reference.CategoryID).Select(x => x.Id).FirstAsync();
        await db.SaveChangesAsync();
    }
}
