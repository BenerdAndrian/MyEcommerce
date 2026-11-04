using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace backend.Tests.Workflows;

// s15n: catalog qua HTTP thật (AppHarness chế độ HTTP): route + binding + validator + middleware + phân quyền cùng lúc.
// Sửa sản phẩm (PUT api/Product/{id}) trước đây chưa có test nào; đổi sang danh mục không tồn tại từng ra 409 chung chung.
public class CatalogHttpWorkflowTests
{
    private const int ProductId = 1;

    private static async Task<(int CategoryId, int OtherCategoryId, int? BrandId)> SeedIdsAsync(AppHarness app)
    {
        await using var db = app.CreateDbContext();
        var product = await db.Set<ef.Product>().AsNoTracking().SingleAsync(x => x.Id == ProductId);
        var other = await db.Set<es.Category>().AsNoTracking().Where(x => x.Id != product.CategoryID).Select(x => x.Id).FirstAsync();
        return (product.CategoryID, other, product.BrandId);
    }

    private static async Task<string> MessageAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("message").GetString()!;

    [Fact]
    public async Task Admin_updates_a_product_and_unknown_category_or_brand_is_rejected()
    {
        await using var app = await AppHarness.StartHttpAsync();
        var (categoryId, otherCategoryId, brandId) = await SeedIdsAsync(app);
        object Body(int category, int? brand, string name = "Áo thun cập nhật") =>
            new { productName = name, categoryID = category, description = "Mô tả mới", brandId = brand };

        app.ActAs(3, "Customer");
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Http.PutAsJsonAsync($"/api/Product/{ProductId}", Body(categoryId, brandId))).StatusCode);

        app.ActAs(1, "Admin");
        var unknownCategory = await app.Http.PutAsJsonAsync($"/api/Product/{ProductId}", Body(999999, brandId));
        Assert.Equal(HttpStatusCode.NotFound, unknownCategory.StatusCode);
        Assert.Equal("Không tìm thấy danh mục.", await MessageAsync(unknownCategory));
        Assert.Equal(HttpStatusCode.BadRequest, (await app.Http.PutAsJsonAsync($"/api/Product/{ProductId}", Body(categoryId, 999999))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await app.Http.PutAsJsonAsync($"/api/Product/{ProductId}", Body(categoryId, brandId, new string('x', 101)))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.Http.PutAsJsonAsync("/api/Product/999999", Body(categoryId, brandId))).StatusCode);

        var ok = await app.Http.PutAsJsonAsync($"/api/Product/{ProductId}", Body(otherCategoryId, null));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var dto = await ok.Content.ReadFromJsonAsync<ProductResponseDto>();
        Assert.Equal(("Áo thun cập nhật", otherCategoryId, (int?)null), (dto!.ProductName, dto.CategoryID, dto.BrandId));

        await using var db = app.CreateDbContext();
        var saved = await db.Set<ef.Product>().AsNoTracking().SingleAsync(x => x.Id == ProductId);
        Assert.Equal(("Áo thun cập nhật", "Mô tả mới", otherCategoryId, (int?)null), (saved.ProductName, saved.Description, saved.CategoryID, saved.BrandId));
    }

    // 2026-11-04: xóa danh mục / option trước đây trả 200 kèm câu chữ thường (không phải JSON) → client JSON lỗi dù đã xóa xong
    [Fact]
    public async Task Catalog_deletes_answer_no_content()
    {
        await using var app = await AppHarness.StartHttpAsync();
        app.ActAs(1, "Admin");
        var category = await (await app.Http.PostAsJsonAsync("/api/Category", new { categoryName = "Danh mục xóa", categoryDescription = "" }))
            .Content.ReadFromJsonAsync<CategoryResponseDto>();
        var deleted = await app.Http.DeleteAsync($"/api/Category/{category!.CategoryID}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Empty(await deleted.Content.ReadAsStringAsync());

        var product = await (await app.Http.PostAsJsonAsync("/api/Product", new { productName = "SP option xóa", description = "d", categoryID = 1, hasOptions = true }))
            .Content.ReadFromJsonAsync<ProductResponseDto>();
        var option = await (await app.Http.PostAsJsonAsync($"/api/ProductOption/{product!.ProductID}", new { name = "Màu", values = new[] { "Đen" } }))
            .Content.ReadFromJsonAsync<ProductOptionResponseDto>();
        var optionDeleted = await app.Http.DeleteAsync($"/api/ProductOption/{option!.ProductOptionID}");
        Assert.Equal(HttpStatusCode.NoContent, optionDeleted.StatusCode);
        Assert.Empty(await optionDeleted.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Attribute_validator_runs_over_http_with_vietnamese_messages()
    {
        await using var app = await AppHarness.StartHttpAsync();
        app.ActAs(1, "Admin");

        var tooLong = await app.Http.PostAsJsonAsync("/api/attributes", new { name = new string('a', 101), unit = "cm", dataType = 0 });
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace(await MessageAsync(tooLong)));
        Assert.Equal(HttpStatusCode.BadRequest,
            (await app.Http.PostAsJsonAsync("/api/attributes", new { name = "Chiều dài", unit = new string('u', 21), dataType = 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await app.Http.PostAsJsonAsync("/api/attributes", new { name = "Chiều dài", unit = "cm", dataType = 99 })).StatusCode);

        var created = await app.Http.PostAsJsonAsync("/api/attributes", new { name = "Chiều dài s15n", unit = "cm", dataType = 0 });
        Assert.True(created.IsSuccessStatusCode, $"{(int)created.StatusCode} {await created.Content.ReadAsStringAsync()}");
        await using var db = app.CreateDbContext();
        Assert.True(await db.Set<global::Attribute>().AnyAsync(x => x.Name == "Chiều dài s15n"));
    }
}
