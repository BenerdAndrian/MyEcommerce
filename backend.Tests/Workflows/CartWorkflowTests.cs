using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Giỏ hàng (s15c coverage): giới hạn tồn kho khi thêm / cộng dồn, hàng ngừng bán, sửa số lượng, chọn để tính khuyến mãi,
// xóa 1 dòng / xóa hết, chặn khách khác. Seed: giỏ 1 của khách 3 = variant 1 × 2 + variant 5 × 1; variant 1 còn 45 bán được.
public class CartWorkflowTests
{
    private const int CustomerId = 3;
    private const int OtherCustomerId = 2;

    private static ICartService Cart(IServiceProvider sp) => sp.GetRequiredService<ICartService>();

    [Fact]
    public async Task Adding_respects_stock_including_what_is_already_in_the_cart()
    {
        await using var app = new AppHarness();
        app.ActAs(CustomerId, "Customer");

        int available;
        await using (var db = app.CreateDbContext())
            available = await db.Set<es.Stock>().Where(x => x.ProductVariantID == 1).SumAsync(x => x.OnHand - x.ReservedQuantity);

        // Đã có 2 trong giỏ: thêm (available - 2) được, thêm 1 nữa vượt tồn → 400, giỏ giữ nguyên
        await app.RunAsync(sp => Cart(sp).AddItemToCartAsync(new AddToCartDto { ProductVariantId = 1, Quantity = available - 2 }));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Cart(sp).AddItemToCartAsync(new AddToCartDto { ProductVariantId = 1, Quantity = 1 })));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Cart(sp).AddItemToCartAsync(new AddToCartDto { ProductVariantId = 2, Quantity = 100_000 })));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Cart(sp).AddItemToCartAsync(new AddToCartDto { ProductVariantId = 999_999, Quantity = 1 })));

        var items = await app.RunAsync(sp => Cart(sp).GetCartItemsAsync());
        Assert.Equal(available, items.Single(x => x.ProductVariantID == 1).Quantity);
    }

    [Fact]
    public async Task Inactive_variants_cannot_be_added()
    {
        await using var app = new AppHarness();
        await using (var db = app.CreateDbContext())
        {
            var variant = await db.Set<ProductVariants>().SingleAsync(x => x.Id == 2);
            variant.IsActive = false;
            await db.SaveChangesAsync();
        }

        app.ActAs(CustomerId, "Customer");
        var error = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Cart(sp).AddItemToCartAsync(new AddToCartDto { ProductVariantId = 2, Quantity = 1 })));
        Assert.Equal(ProductAvailability.NotSellableMessage, error.Message);
    }

    [Fact]
    public async Task Owner_updates_selects_removes_and_clears_while_others_cannot_touch_the_cart()
    {
        await using var app = new AppHarness();
        app.ActAs(CustomerId, "Customer");
        var items = await app.RunAsync(sp => Cart(sp).GetCartItemsAsync());
        var first = items.Single(x => x.ProductVariantID == 1).CartItemID;
        var second = items.Single(x => x.ProductVariantID == 5).CartItemID;

        // Khách khác: không thấy / không sửa được dòng của giỏ này
        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Cart(sp).UpdateCartItemQuantityAsync(first, new UpdateCartItemQuantityRequest { Quantity = 1 })));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Cart(sp).RemoveCartItemAsync(first, [], [])));

        app.ActAs(CustomerId, "Customer");
        // Chưa chọn dòng nào: chưa có bảng tính → áp mã báo lỗi rõ
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Cart(sp).ApplyVoucherOrCouponAsync([], new PromotionImplementation())));

        await app.RunAsync(sp => Cart(sp).UpdateCartItemQuantityAsync(first, new UpdateCartItemQuantityRequest { Quantity = 3 }));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Cart(sp).UpdateCartItemQuantityAsync(first, new UpdateCartItemQuantityRequest { Quantity = 1_000_000 })));

        var calculation = await app.RunAsync(sp => Cart(sp).SelectCartItemsAsync([first, second], []));
        Assert.Equal(2, calculation.Items.Count);
        // Chọn id không thuộc giỏ: bị bỏ qua (chỉ tin dòng của giỏ hiện tại)
        var onlyMine = await app.RunAsync(sp => Cart(sp).SelectCartItemsAsync([first, 999_999], []));
        Assert.Single(onlyMine.Items);

        await app.RunAsync(sp => Cart(sp).RemoveCartItemAsync(second, [first], []));
        var afterRemove = await app.RunAsync(sp => Cart(sp).GetCartItemsAsync());
        Assert.Equal((1, 3), (afterRemove.Count, afterRemove.Single().Quantity));

        await app.RunAsync(sp => Cart(sp).DeleteAllCartItemsByIdAsync());
        Assert.Empty(await app.RunAsync(sp => Cart(sp).GetCartItemsAsync()));
    }

    // s15i: sửa / xóa một dòng ĐANG được chọn thì bảng tính khuyến mãi được tính lại cho các dòng còn chọn;
    // dòng không được chọn chỉ lưu DB (null); bỏ dòng chọn cuối cùng → bảng tính rỗng + xóa cache
    [Fact]
    public async Task Changing_selected_lines_recalculates_and_removing_the_last_one_clears_the_calculation()
    {
        await using var app = new AppHarness();
        app.ActAs(CustomerId, "Customer");
        var items = await app.RunAsync(sp => Cart(sp).GetCartItemsAsync());
        var first = items.Single(x => x.ProductVariantID == 1).CartItemID;
        var second = items.Single(x => x.ProductVariantID == 5).CartItemID;

        Assert.Null(await app.RunAsync(sp => Cart(sp).UpdateCartItemQuantityAsync(first, new UpdateCartItemQuantityRequest { Quantity = 1 })));

        await app.RunAsync(sp => Cart(sp).SelectCartItemsAsync([first, second], []));
        var updated = await app.RunAsync(sp => Cart(sp).UpdateCartItemQuantityAsync(first,
            new UpdateCartItemQuantityRequest { Quantity = 2, SelectedCartItemIds = [first, second] }));
        Assert.Equal(2, updated!.Items.Count);

        var afterRemove = await app.RunAsync(sp => Cart(sp).RemoveCartItemAsync(second, [first, second], []));
        Assert.Single(afterRemove!.Items);

        var empty = await app.RunAsync(sp => Cart(sp).RemoveCartItemAsync(first, [first], []));
        Assert.Empty(empty!.Items);
        Assert.Empty(await app.RunAsync(sp => Cart(sp).GetCartItemsAsync()));
        Assert.Null(await app.Redis.GetAsync<CartCalculationCache>(InteractHub.Api.Infrastructure.Redis.RedisKeys.CartCalculation(CustomerId)));
    }
}
