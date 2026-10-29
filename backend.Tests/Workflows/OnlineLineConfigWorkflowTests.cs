using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// s15v 1d-online (design/online-line-config.md): cùng món khác tùy chọn chế biến là các dòng riêng ở giỏ, phiên checkout và đơn online;
// khuyến mại / giao hàng / kho tính theo tổng của món, khi dựng đơn phần phân bổ được chia cho từng dòng.
public class OnlineLineConfigWorkflowTests
{
    private const int CustomerId = 3;
    private const int WarehouseId = 1;

    private static ICartService Cart(IServiceProvider sp) => sp.GetRequiredService<ICartService>();
    private static ICheckoutService Checkout(IServiceProvider sp) => sp.GetRequiredService<ICheckoutService>();
    private static IOrderService Orders(IServiceProvider sp) => sp.GetRequiredService<IOrderService>();

    private sealed record Setup(AppHarness App, int VariantId, int ProductId, int Quantity, int LessIce, int NoIce);

    private static async Task<Setup> SetupAsync()
    {
        var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);
        int variantId, productId, quantity;
        await using (var db = app.CreateDbContext())
        {
            var cartItem = await db.Set<es.CartItem>().Include(x => x.ProductVariants).SingleAsync(x => x.Id == 1);
            (variantId, productId, quantity) = (cartItem.ProductVariantID, cartItem.ProductVariants.ProductID, cartItem.Quantity);
            foreach (var stock in await db.Set<es.Stock>().Where(x => x.ProductVariantID == variantId).ToListAsync())
                (stock.OnHand, stock.ReservedQuantity) = (stock.WarehouseID == WarehouseId ? 100 : 0, 0);
            await db.SaveChangesAsync();
        }
        app.ActAs(1, "Admin");
        var group = await app.RunAsync(sp => sp.GetRequiredService<IModifierService>().CreateAsync(new ModifierGroupUpsertDto
        {
            Name = "Đá", MinSelect = 1, MaxSelect = 1,
            Options = [new() { Name = "Bình thường", IsDefault = true }, new() { Name = "Ít đá" }, new() { Name = "Không đá" }]
        }));
        await app.RunAsync(sp => sp.GetRequiredService<IModifierService>().SetForProductAsync(productId, [group.ModifierGroupId]));
        app.ActAs(CustomerId, "Customer");
        return new Setup(app, variantId, productId, quantity, group.Options.Single(x => x.Name == "Ít đá").OptionId,
            group.Options.Single(x => x.Name == "Không đá").OptionId);
    }

    [Fact]
    public async Task Same_product_with_other_options_is_its_own_line_from_cart_to_order()
    {
        var s = await SetupAsync();
        await using var _d = s.App;

        // Giỏ: thêm cùng món "ít đá" hai lần → một dòng mới (gộp); dòng cũ (mặc định) giữ nguyên
        var added = await s.App.RunAsync(sp => Cart(sp).AddItemToCartAsync(new AddToCartDto { ProductVariantId = s.VariantId, Quantity = 1, ModifierOptionIds = [s.LessIce] }));
        await s.App.RunAsync(sp => Cart(sp).AddItemToCartAsync(new AddToCartDto { ProductVariantId = s.VariantId, Quantity = 1, ModifierOptionIds = [s.LessIce] }));
        var cart = await s.App.RunAsync(sp => Cart(sp).GetCartItemsAsync());
        var lessIceLine = cart.Single(x => x.CartItemID == added.CartItemID);
        Assert.Equal((2, "Đá: Ít đá"), (lessIceLine.Quantity, lessIceLine.Modifiers.Single()));
        Assert.Equal(2, cart.Count(x => x.ProductVariantID == s.VariantId));
        // Đổi dòng ít đá sang cách làm đã có ở dòng khác → 409
        await s.App.RunAsync(sp => Cart(sp).SetItemModifiersAsync(1, []));
        await Assert.ThrowsAsync<ConflictException>(() => s.App.RunAsync(sp => Cart(sp).SetItemModifiersAsync(added.CartItemID, [])));
        await Assert.ThrowsAsync<BadRequestException>(() => s.App.RunAsync(sp => Cart(sp).SetItemModifiersAsync(added.CartItemID, [s.LessIce, s.NoIce])));

        // Checkout từ giỏ: 2 dòng cùng món (LineId riêng), khuyến mại / giao hàng theo tổng
        await s.App.RunAsync(sp => Cart(sp).SelectCartItemsAsync([1, 2, added.CartItemID], []));
        var checkout = await s.App.RunAsync(sp => Checkout(sp).CheckoutMyCartAsync());
        var lines = checkout.CheckoutItems.Where(x => x.ProductVariantId == s.VariantId).OrderBy(x => x.LineId).ToList();
        Assert.Equal(2, lines.Count);
        Assert.Equal(["Đá: Bình thường", "Đá: Ít đá"], lines.Select(x => x.Modifiers.Single()));
        Assert.Equal(checkout.CheckoutItems.Count, checkout.CheckoutItems.Select(x => x.LineId).Distinct().Count());
        // G2: route cũ theo variant → 400 khi món có nhiều dòng; route theo dòng chạy
        await Assert.ThrowsAsync<BadRequestException>(() => s.App.RunAsync(sp => Checkout(sp).SetItemNoteAsync(checkout.CheckoutSessionId, s.VariantId, "x")));
        await s.App.RunAsync(sp => Checkout(sp).SetLineNoteAsync(checkout.CheckoutSessionId, lines[1].LineId, "ly ít đá mang về"));

        var placed = await s.App.RunAsync(sp => Orders(sp).PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));
        Assert.Equal(checkout.TotalPromotionAppliedOrderPrice, placed.TotalAmount);

        await using var db = s.App.CreateDbContext();
        var order = await db.Orders.AsNoTracking().Include(x => x.OrderItems).ThenInclude(x => x.Modifiers)
            .Include(x => x.OrderWarehouses).ThenInclude(x => x.Items)
            .Include(x => x.OrderWarehouses).ThenInclude(x => x.Shipments).ThenInclude(x => x.Parcels).ThenInclude(x => x.ParcelItems)
            .AsSplitQuery().SingleAsync(x => x.Id == placed.OrderId);
        var items = order.OrderItems.Where(x => x.ProductVariantID == s.VariantId && !x.IsFreeLine).OrderBy(x => x.Id).ToList();
        Assert.Equal([(s.Quantity, "Bình thường", (string?)null), (2, "Ít đá", "ly ít đá mang về")],
            items.Select(x => (x.Quantity, x.Modifiers.Single().OptionName, x.CustomerNote)));
        // Kho / kiện chia đúng theo dòng; phí ship các dòng cộng lại = phí của món
        var warehouseItems = order.OrderWarehouses.SelectMany(x => x.Items).Where(x => x.ProductVariantId == s.VariantId).ToList();
        var parcelItems = order.OrderWarehouses.SelectMany(x => x.Shipments).SelectMany(x => x.Parcels).SelectMany(x => x.ParcelItems)
            .Where(x => x.ProductVariantId == s.VariantId).ToList();
        foreach (var item in items)
        {
            Assert.Equal(item.Quantity, warehouseItems.Where(x => x.OrderItemId == item.Id).Sum(x => x.Quantity));
            Assert.Equal(item.Quantity, parcelItems.Where(x => x.OrderItemId == item.Id).Sum(x => x.Quantity));
        }
        Assert.Equal(warehouseItems.Sum(x => x.CheckoutShippingFee), items.Sum(x => x.ShippingFeeAmount));
        Assert.Equal(order.TotalAmount, order.OrderItems.Sum(x => x.UnitPrice * x.Quantity - x.ProductDiscountAmount - x.LoyaltyDiscountAmount
            + x.ShippingFeeAmount - x.ShippingDiscountAmount - x.OrderShippingDiscountAmount) + order.AddOnAmount);
        // Đúng các dòng giỏ đã mua bị xóa
        Assert.False(await db.Set<es.CartItem>().AnyAsync(x => x.Id == 1 || x.Id == 2 || x.Id == added.CartItemID));
    }

    [Fact]
    public async Task Address_change_re_plans_and_splits_the_product_across_its_lines_again()
    {
        var s = await SetupAsync();
        await using var _d = s.App;
        var added = await s.App.RunAsync(sp => Cart(sp).AddItemToCartAsync(new AddToCartDto { ProductVariantId = s.VariantId, Quantity = 2, ModifierOptionIds = [s.NoIce] }));
        await s.App.RunAsync(sp => Cart(sp).SelectCartItemsAsync([1, added.CartItemID], []));
        var checkout = await s.App.RunAsync(sp => Checkout(sp).CheckoutMyCartAsync());
        var placed = await s.App.RunAsync(sp => Orders(sp).PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));
        int reserved;
        int addressId;
        await using (var db = s.App.CreateDbContext())
        {
            reserved = await db.Set<es.Stock>().Where(x => x.ProductVariantID == s.VariantId).SumAsync(x => x.ReservedQuantity);
            addressId = (await db.Set<UserAddress>().AsNoTracking().FirstAsync(x => x.UserId == CustomerId)).Id;
        }
        Assert.Equal(s.Quantity + 2, reserved);

        var changed = await s.App.RunAsync(sp => Orders(sp).ChangeShippingAddressAsync(placed.OrderId, addressId));
        Assert.Equal(placed.TotalAmount, changed.TotalAmount);
        await using var verify = s.App.CreateDbContext();
        Assert.Equal(reserved, await verify.Set<es.Stock>().Where(x => x.ProductVariantID == s.VariantId).SumAsync(x => x.ReservedQuantity));
        var items = await verify.OrderItems.AsNoTracking().Where(x => x.OrderID == placed.OrderId && x.ProductVariantID == s.VariantId).ToListAsync();
        var warehouseItems = await verify.Set<OrderWarehouseItem>().AsNoTracking().Where(x => x.OrderWarehouse.OrderId == placed.OrderId && x.ProductVariantId == s.VariantId).ToListAsync();
        Assert.Equal(2, items.Count);
        foreach (var item in items)
            Assert.Equal(item.Quantity, warehouseItems.Where(x => x.OrderItemId == item.Id).Sum(x => x.Quantity));
    }

    [Fact]
    public async Task Buy_now_takes_options_and_unknown_options_are_refused()
    {
        var s = await SetupAsync();
        await using var _d = s.App;
        await Assert.ThrowsAsync<BadRequestException>(() => s.App.RunAsync(sp => Checkout(sp).CheckoutItemAsync(s.VariantId,
            new CheckoutItemDto { Quantity = 1, ModifierOptionIds = [999_999] })));
        var checkout = await s.App.RunAsync(sp => Checkout(sp).CheckoutItemAsync(s.VariantId, new CheckoutItemDto { Quantity = 1, ModifierOptionIds = [s.NoIce] }));
        var line = checkout.CheckoutItems.Single();
        Assert.Equal((1, "Đá: Không đá"), (line.LineId, line.Modifiers.Single()));
        var placed = await s.App.RunAsync(sp => Orders(sp).PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));
        await using var db = s.App.CreateDbContext();
        Assert.Equal("Không đá", (await db.Set<es.OrderItemModifier>().SingleAsync(x => x.OrderItem.OrderID == placed.OrderId)).OptionName);
    }

    [Fact]
    public void Line_rules_aggregate_by_variant_and_split_discounts()
    {
        CheckoutItem Line(int variant, int quantity) => new() { ProductVariantId = variant, Quantity = quantity, UnitPrice = 10_000m };
        var lines = new List<CheckoutItem> { Line(1, 2), Line(1, 1), Line(2, 1) };
        Assert.Equal([(1, 3), (2, 1)], CheckoutLineRules.ByVariant(lines).Select(x => (x.ProductVariantId, x.Quantity)));
        CheckoutLineRules.ApplyItemDiscounts(lines, new PromotionEvaluationResultDto
        {
            Items = [new PromotionItemEvaluateResultDto { ProductVariantId = 1, DiscountAmount = 3_000m }],
            Order = new OrderPromotionEvaluateResultDto()
        }, "VND");
        Assert.Equal([2_000m, 1_000m, 0m], lines.Select(x => x.DiscountAmount!.Value));
        CheckoutLineRules.Number(lines);
        Assert.Throws<BadRequestException>(() => CheckoutLineRules.SingleByVariant(lines, 1));
        Assert.Equal(3, CheckoutLineRules.SingleByVariant(lines, 2).LineId);
        Assert.Throws<NotFoundException>(() => CheckoutLineRules.Line(lines, 9));
    }
}
