using System.Net;
using System.Net.Http.Json;
using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace backend.Tests.Workflows;

// s15n: giỏ hàng qua HTTP thật. Khách chưa có giỏ thêm món đầu tiên → giỏ được tạo; số lượng ≤ 0 bị chặn ở binding;
// thêm lại cùng món → cộng dồn; xóa 1 món bằng DELETE không body (trước đây bắt buộc body JSON → 400).
public class CartHttpWorkflowTests
{
    private const int CustomerWithoutCart = 2;

    [Fact]
    public async Task First_item_creates_the_cart_and_a_plain_delete_removes_it()
    {
        await using var app = await AppHarness.StartHttpAsync();
        await using (var db = app.CreateDbContext())
            Assert.False(await db.Set<es.Cart>().AnyAsync(x => x.UserID == CustomerWithoutCart));

        app.CurrentUser.Anonymous = true;
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await app.Http.PostAsJsonAsync("/api/Cart/items", new { productVariantId = 1, quantity = 1 })).StatusCode);

        app.ActAs(CustomerWithoutCart, "Customer");
        Assert.Equal(HttpStatusCode.BadRequest,
            (await app.Http.PostAsJsonAsync("/api/Cart/items", new { productVariantId = 1, quantity = 0 })).StatusCode);

        var added = await app.Http.PostAsJsonAsync("/api/Cart/items", new { productVariantId = 1, quantity = 1 });
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        var item = (await added.Content.ReadFromJsonAsync<CartItemResponseDto>())!;
        Assert.Equal((1, 1), (item.ProductVariantID, item.Quantity));

        var again = await (await app.Http.PostAsJsonAsync("/api/Cart/items", new { productVariantId = 1, quantity = 2 }))
            .Content.ReadFromJsonAsync<CartItemResponseDto>();
        Assert.Equal((item.CartItemID, 3), (again!.CartItemID, again.Quantity));

        await using (var db = app.CreateDbContext())
        {
            var cart = await db.Set<es.Cart>().AsNoTracking().SingleAsync(x => x.UserID == CustomerWithoutCart);
            Assert.Equal(3, (await db.Set<es.CartItem>().AsNoTracking().SingleAsync(x => x.CartID == cart.Id)).Quantity);
        }

        // Khách khác không xóa được món của mình
        app.ActAs(3, "Customer");
        Assert.False((await app.Http.DeleteAsync($"/api/Cart/items/{item.CartItemID}")).IsSuccessStatusCode);

        app.ActAs(CustomerWithoutCart, "Customer");
        var removed = await app.Http.DeleteAsync($"/api/Cart/items/{item.CartItemID}");
        Assert.True(removed.IsSuccessStatusCode, $"{(int)removed.StatusCode} {await removed.Content.ReadAsStringAsync()}");
        await using (var db = app.CreateDbContext())
            Assert.False(await db.Set<es.CartItem>().AnyAsync(x => x.Id == item.CartItemID));
    }
}
