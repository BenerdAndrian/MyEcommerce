using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Add-on phase 2 (s15r): khách chọn add-on ở giỏ / mua ngay / checkout → tổng tiền (add-on giá đầy đủ, ngoài khuyến mại) → đặt
// hàng kiểm lại theo DB, chụp OrderItemAddOn, vật tư thành dòng giá 0 giữ tồn ở kho giao dòng cha; hủy trả tồn vật tư.
// Sản phẩm / giỏ đọc từ seed harness (giỏ khách 3 có dòng 1, 2), không hardcode giá.
public class AddOnCheckoutWorkflowTests
{
    private const int CustomerId = 3;
    private const int WarehouseId = 1;

    private static ICheckoutService Checkout(IServiceProvider sp) => sp.GetRequiredService<ICheckoutService>();
    private static IOrderService Orders(IServiceProvider sp) => sp.GetRequiredService<IOrderService>();
    private static IProductAddOnService AddOns(IServiceProvider sp) => sp.GetRequiredService<IProductAddOnService>();
    private static ICartAddOnService CartAddOns(IServiceProvider sp) => sp.GetRequiredService<ICartAddOnService>();

    internal sealed record Setup(AppHarness App, int CartItemId, int VariantId, int ProductId, int Quantity,
        int EngravingId, int WrapId, int RedChoiceId, int MaterialVariantId);

    // Admin tạo: khắc tên (chữ, theo đơn vị) cho sản phẩm của dòng giỏ 1; gói quà (lựa chọn, theo dòng, 1 vật tư/lần) cho danh mục.
    // Vật tư = variant không có trong giỏ, tồn ở kho 1 = materialStock.
    internal static async Task<Setup> SetupAsync(int materialStock = 5)
    {
        var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);

        int cartItemId, variantId, productId, categoryId, quantity, materialId;
        await using (var db = app.CreateDbContext())
        {
            var cartItem = await db.Set<es.CartItem>().Include(x => x.ProductVariants).ThenInclude(x => x.Product)
                .SingleAsync(x => x.Id == 1);
            (cartItemId, variantId, productId, categoryId, quantity) =
                (cartItem.Id, cartItem.ProductVariantID, cartItem.ProductVariants.ProductID, cartItem.ProductVariants.Product.CategoryID, cartItem.Quantity);
            var cartVariants = await db.Set<es.CartItem>().Where(x => x.Id == 1 || x.Id == 2).Select(x => x.ProductVariantID).ToListAsync();

            var material = await db.Set<es.Stock>()
                .Where(x => x.WarehouseID == WarehouseId && !cartVariants.Contains(x.ProductVariantID))
                .OrderBy(x => x.ProductVariantID).FirstAsync();
            materialId = material.ProductVariantID;
            foreach (var stock in await db.Set<es.Stock>().Where(x => x.ProductVariantID == materialId).ToListAsync())
                (stock.OnHand, stock.ReservedQuantity) = (stock.WarehouseID == WarehouseId ? materialStock : 0, 0);
            await db.SaveChangesAsync();
        }

        await app.ActAsAdminOperatorAsync(1);
        var engraving = await app.RunAsync(sp => AddOns(sp).CreateAsync(new ProductAddOnUpsertDto
        {
            ProductId = productId, Name = "Khắc tên", Price = 30_000m, InputType = AddOnInputType.Text, MaxTextLength = 20,
            PricingBasis = AddOnPricingBasis.PerUnit, IsRefundable = false, IsPersonalised = true
        }));
        var wrap = await app.RunAsync(sp => AddOns(sp).CreateAsync(new ProductAddOnUpsertDto
        {
            CategoryId = categoryId, Name = "Gói quà", InputType = AddOnInputType.Choice, PricingBasis = AddOnPricingBasis.PerLine,
            MaterialVariantId = materialId, MaterialQuantity = 1,
            Choices = [new() { Label = "Giấy đỏ", Price = 15_000m }, new() { Label = "Thiệp", Price = 0m }]
        }));

        app.ActAs(CustomerId, "Customer");
        return new Setup(app, cartItemId, variantId, productId, quantity, engraving.AddOnId, wrap.AddOnId, wrap.Choices[0].ChoiceId, materialId);
    }

    private static List<AddOnSelectionInput> Both(Setup s) =>
    [
        new() { AddOnId = s.EngravingId, Text = "  Minh  " },
        new() { AddOnId = s.WrapId, ChoiceId = s.RedChoiceId }
    ];

    private static async Task<(int OnHand, int Reserved)> MaterialStockAsync(Setup s)
    {
        await using var db = s.App.CreateDbContext();
        var stock = await db.Set<es.Stock>().AsNoTracking().SingleAsync(x => x.ProductVariantID == s.MaterialVariantId && x.WarehouseID == WarehouseId);
        return (stock.OnHand, stock.ReservedQuantity);
    }

    private static async Task<CheckoutResultDto> CartCheckoutAsync(Setup s)
    {
        await s.App.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        return await s.App.RunAsync(sp => Checkout(sp).CheckoutMyCartAsync());
    }

    private static decimal ExpectedTotal(CheckoutResultDto c) => CheckoutPricing.CalculateOrderTotal(
        c.TotalOrderSubtotal, c.DiscountOnTotal, c.AddOnAmount, c.LoyaltyDiscountAmount, c.TotalShippingFee, c.DiscountShippingFee, "VND");

    [Fact]
    public async Task Cart_addons_flow_into_checkout_order_snapshot_and_material_stock()
    {
        var s = await SetupAsync();
        await using var _d = s.App;
        var expectedAddOns = 30_000m * s.Quantity + 15_000m;

        var line = await s.App.RunAsync(sp => CartAddOns(sp).SetAsync(s.CartItemId, Both(s)));
        Assert.Equal(expectedAddOns, line.AddOnAmount);
        Assert.Equal("Minh", line.AddOns.Single(x => x.AddOnId == s.EngravingId).Text);

        var cart = await s.App.RunAsync(sp => sp.GetRequiredService<ICartService>().GetCartItemsAsync());
        Assert.Equal(expectedAddOns, cart.Single(x => x.CartItemID == s.CartItemId).AddOnAmount);

        var checkout = await CartCheckoutAsync(s);
        Assert.Equal(expectedAddOns, checkout.AddOnAmount);
        Assert.Equal(expectedAddOns, checkout.CheckoutItems.Single(x => x.ProductVariantId == s.VariantId).AddOnAmount);
        Assert.Equal(ExpectedTotal(checkout), checkout.TotalPromotionAppliedOrderPrice);

        // Đổi add-on trong phiên: bỏ khắc → tổng giảm đúng phần khắc, phí ship không đổi
        var changed = await s.App.RunAsync(sp => Checkout(sp).SetItemAddOnsAsync(checkout.CheckoutSessionId, s.VariantId,
            [new() { AddOnId = s.WrapId, ChoiceId = s.RedChoiceId }]));
        Assert.Equal(15_000m, changed.AddOnAmount);
        Assert.Equal(checkout.TotalPromotionAppliedOrderPrice - 30_000m * s.Quantity, changed.TotalPromotionAppliedOrderPrice);
        Assert.Equal(checkout.TotalShippingFee, changed.TotalShippingFee);
        await s.App.RunAsync(sp => Checkout(sp).SetItemAddOnsAsync(checkout.CheckoutSessionId, s.VariantId, Both(s)));

        var before = await MaterialStockAsync(s);
        var placed = await s.App.RunAsync(sp => Orders(sp).PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));
        Assert.Equal(checkout.TotalPromotionAppliedOrderPrice, placed.TotalAmount);

        await using (var db = s.App.CreateDbContext())
        {
            var order = await db.Orders.AsNoTracking().Include(x => x.OrderItems).ThenInclude(x => x.AddOns).SingleAsync(x => x.Id == placed.OrderId);
            Assert.Equal(expectedAddOns, order.AddOnAmount);
            var parent = order.OrderItems.Single(x => x.ProductVariantID == s.VariantId && !x.IsFreeLine);
            Assert.Equal(2, parent.AddOns.Count);
            var engraving = parent.AddOns.Single(x => x.AddOnId == s.EngravingId);
            Assert.Equal(("Khắc tên", "Minh", 30_000m * s.Quantity, s.Quantity, false, true),
                (engraving.Name, engraving.Text, engraving.Amount, engraving.ChargeQuantity, engraving.IsRefundable, engraving.IsPersonalised));
            Assert.Equal(("Giấy đỏ", 15_000m, 1), parent.AddOns.Where(x => x.AddOnId == s.WrapId).Select(x => (x.ChoiceLabel, x.Amount, x.MaterialQuantity)).Single());

            var material = order.OrderItems.Single(x => x.IsAddOnMaterial);
            Assert.Equal((s.MaterialVariantId, 1, 0m, parent.Id, WarehouseId), (material.ProductVariantID, material.Quantity, material.UnitPrice, material.AddOnParentOrderItemId, material.WarehouseId));
            Assert.Equal((0m, 0m), (material.ProductDiscountAmount, material.ShippingFeeAmount));

            var warehouseItem = await db.Set<OrderWarehouseItem>().AsNoTracking().SingleAsync(x => x.OrderItemId == material.Id);
            Assert.Equal(OrderWarehouseItemType.AddOnMaterial, warehouseItem.Type);
            Assert.Equal(order.TotalAmount, (await db.Set<es.Payment>().AsNoTracking().SingleAsync(x => x.OrderId == order.Id && x.AfterSaleId == null)).Amount);

            // Giỏ: dòng đã mua bị xóa kèm lựa chọn add-on
            Assert.False(await db.Set<CartItemAddOn>().AnyAsync(x => x.CartItemId == s.CartItemId));
        }
        Assert.Equal(before.Reserved + 1, (await MaterialStockAsync(s)).Reserved);

        // Khách xem đơn thấy add-on + dòng vật tư gắn dòng cha
        var detail = await s.App.RunAsync(sp => Orders(sp).GetMyOrderDetailAsync(placed.OrderId));
        Assert.Equal(expectedAddOns, detail.AddOnAmount);
        var parentDto = detail.OrderItems.Single(x => x.ProductVariantID == s.VariantId && !x.IsAddOnMaterial);
        Assert.Equal(2, parentDto.AddOns.Count);
        Assert.Equal(parentDto.OrderItemID, detail.OrderItems.Single(x => x.IsAddOnMaterial).AddOnParentOrderItemId);

        // Add-on đã nằm trong đơn: Admin không xóa được (tắt thay vì xóa)
        await s.App.ActAsAdminOperatorAsync(1);
        await Assert.ThrowsAsync<ConflictException>(() => s.App.RunAsync(sp => AddOns(sp).DeleteAsync(s.WrapId)));

        // Khách hủy đơn chưa trả → tồn vật tư trả lại
        s.App.ActAs(CustomerId, "Customer");
        await s.App.RunAsync(sp => Orders(sp).DeleteOrderByIdAsync(placed.OrderId));
        Assert.Equal(before.Reserved, (await MaterialStockAsync(s)).Reserved);
    }

    [Fact]
    public async Task Placement_rechecks_addons_and_material_stock()
    {
        var s = await SetupAsync(materialStock: 1);
        await using var _d = s.App;
        await s.App.RunAsync(sp => CartAddOns(sp).SetAsync(s.CartItemId, Both(s)));
        var checkout = await CartCheckoutAsync(s);

        // Admin đổi giá sau khi khách checkout → đặt hàng 400 (checkout lại)
        await s.App.ActAsAdminOperatorAsync(1);
        var engraving = await s.App.RunAsync(sp => AddOns(sp).GetAsync(s.EngravingId));
        await s.App.RunAsync(sp => AddOns(sp).UpdateAsync(s.EngravingId, new ProductAddOnUpsertDto
        {
            ProductId = engraving.ProductId, Name = engraving.Name, Price = 35_000m, InputType = engraving.InputType,
            MaxTextLength = engraving.MaxTextLength, PricingBasis = engraving.PricingBasis, IsRefundable = false, IsPersonalised = true
        }));
        s.App.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => s.App.RunAsync(sp => Orders(sp).PlaceOrderAsync(checkout.CheckoutSessionId.ToString())));

        // Chọn lại trong phiên (giá mới) rồi vật tư bị dùng hết trước khi đặt → 400, không tạo đơn
        await s.App.RunAsync(sp => Checkout(sp).SetItemAddOnsAsync(checkout.CheckoutSessionId, s.VariantId, Both(s)));
        await using (var db = s.App.CreateDbContext())
        {
            var stock = await db.Set<es.Stock>().SingleAsync(x => x.ProductVariantID == s.MaterialVariantId && x.WarehouseID == WarehouseId);
            stock.ReservedQuantity = stock.OnHand;
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<BadRequestException>(() => s.App.RunAsync(sp => Orders(sp).PlaceOrderAsync(checkout.CheckoutSessionId.ToString())));
        await using (var db = s.App.CreateDbContext())
            Assert.False(await db.Orders.AnyAsync(x => x.UserID == CustomerId && x.AddOnAmount > 0));

        // Add-on bị tắt → chọn lại trong phiên 400
        await s.App.ActAsAdminOperatorAsync(1);
        await s.App.RunAsync(sp => AddOns(sp).SetActiveAsync(s.EngravingId, false));
        s.App.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => s.App.RunAsync(sp =>
            Checkout(sp).SetItemAddOnsAsync(checkout.CheckoutSessionId, s.VariantId, [new() { AddOnId = s.EngravingId, Text = "A" }])));
    }

    [Fact]
    public async Task Invalid_selections_are_refused_and_cart_lines_are_owner_only()
    {
        var s = await SetupAsync(materialStock: 0);
        await using var _d = s.App;
        Task Set(List<AddOnSelectionInput> selections) => s.App.RunAsync(sp => CartAddOns(sp).SetAsync(s.CartItemId, selections));

        await Assert.ThrowsAsync<BadRequestException>(() => Set([new() { AddOnId = s.EngravingId }]));                                 // thiếu chữ
        await Assert.ThrowsAsync<BadRequestException>(() => Set([new() { AddOnId = s.EngravingId, Text = new string('a', 21) }]));     // quá dài
        await Assert.ThrowsAsync<BadRequestException>(() => Set([new() { AddOnId = s.WrapId, ChoiceId = 999_999 }]));                // lựa chọn lạ
        await Assert.ThrowsAsync<BadRequestException>(() => Set([new() { AddOnId = s.EngravingId, Text = "A" }, new() { AddOnId = s.EngravingId, Text = "B" }]));
        await Assert.ThrowsAsync<BadRequestException>(() => Set([new() { AddOnId = 999_999 }]));
        await Assert.ThrowsAsync<BadRequestException>(() => Set([new() { AddOnId = s.WrapId, ChoiceId = s.RedChoiceId }]));          // hết vật tư

        // Add-on danh mục bị Admin tắt cho sản phẩm → 400
        await s.App.ActAsAdminOperatorAsync(1);
        await s.App.RunAsync(sp => AddOns(sp).SetExclusionsAsync(s.ProductId, [s.WrapId]));
        await using (var db = s.App.CreateDbContext())
        {
            foreach (var stock in await db.Set<es.Stock>().Where(x => x.ProductVariantID == s.MaterialVariantId && x.WarehouseID == WarehouseId).ToListAsync())
                stock.OnHand = 10;
            await db.SaveChangesAsync();
        }
        s.App.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => Set([new() { AddOnId = s.WrapId, ChoiceId = s.RedChoiceId }]));

        // Đúng → lưu; rỗng → bỏ hết; dòng giỏ của người khác → 404
        Assert.Equal(30_000m * s.Quantity, (await s.App.RunAsync(sp => CartAddOns(sp).SetAsync(s.CartItemId, [new() { AddOnId = s.EngravingId, Text = "A" }]))).AddOnAmount);
        Assert.Equal(0m, (await s.App.RunAsync(sp => CartAddOns(sp).SetAsync(s.CartItemId, []))).AddOnAmount);
        s.App.ActAs(2, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => Set([]));
    }

    // Đổi địa chỉ: vật tư được phân bổ lại cùng đơn (trả tồn cũ, giữ tồn mới), add-on + tổng tiền không đổi
    [Fact]
    public async Task Address_change_reallocates_material_and_keeps_addon_amounts()
    {
        var s = await SetupAsync();
        await using var _d = s.App;
        await s.App.RunAsync(sp => CartAddOns(sp).SetAsync(s.CartItemId, Both(s)));
        var checkout = await CartCheckoutAsync(s);
        var placed = await s.App.RunAsync(sp => Orders(sp).PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));
        var reservedAfterPlacement = (await MaterialStockAsync(s)).Reserved;

        int addressId;
        await using (var db = s.App.CreateDbContext())
            addressId = (await db.Set<UserAddress>().AsNoTracking().FirstAsync(x => x.UserId == CustomerId)).Id;

        var changed = await s.App.RunAsync(sp => Orders(sp).ChangeShippingAddressAsync(placed.OrderId, addressId));
        Assert.Equal(placed.TotalAmount, changed.TotalAmount);
        Assert.Equal(reservedAfterPlacement, (await MaterialStockAsync(s)).Reserved);

        await using (var db = s.App.CreateDbContext())
        {
            var order = await db.Orders.AsNoTracking().Include(x => x.OrderItems).ThenInclude(x => x.AddOns).SingleAsync(x => x.Id == placed.OrderId);
            Assert.Equal(30_000m * s.Quantity + 15_000m, order.AddOnAmount);
            Assert.Equal(2, order.OrderItems.Single(x => x.ProductVariantID == s.VariantId && !x.IsFreeLine).AddOns.Count);
            var material = order.OrderItems.Single(x => x.IsAddOnMaterial);
            Assert.Equal(1, await db.Set<OrderWarehouseItem>().AsNoTracking()
                .Where(x => x.OrderItemId == material.Id && x.Type == OrderWarehouseItemType.AddOnMaterial).SumAsync(x => x.Quantity));
        }
    }

    [Fact]
    public async Task Buy_now_with_addons_places_an_order_with_the_same_total()
    {
        var s = await SetupAsync();
        await using var _d = s.App;

        var checkout = await s.App.RunAsync(sp => Checkout(sp).CheckoutItemAsync(s.VariantId,
            new CheckoutItemDto { Quantity = 2, AddOns = Both(s) }));
        Assert.Equal(30_000m * 2 + 15_000m, checkout.AddOnAmount);
        Assert.Equal(ExpectedTotal(checkout), checkout.TotalPromotionAppliedOrderPrice);

        var placed = await s.App.RunAsync(sp => Orders(sp).PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));
        Assert.Equal(checkout.TotalPromotionAppliedOrderPrice, placed.TotalAmount);

        await Assert.ThrowsAsync<BadRequestException>(() => s.App.RunAsync(sp => Checkout(sp).CheckoutItemAsync(s.VariantId,
            new CheckoutItemDto { Quantity = 1, AddOns = [new() { AddOnId = s.EngravingId }] })));
    }

    [Fact]
    public void Loyalty_discount_is_shared_with_addon_rows_and_free_lines_get_nothing()
    {
        var line = new es.OrderItem { ProductVariantID = 1, UnitPrice = 100_000m, Quantity = 1 };
        line.AddOns.Add(new OrderItemAddOn { Amount = 50_000m });
        var other = new es.OrderItem { ProductVariantID = 2, UnitPrice = 50_000m, Quantity = 1 };
        var material = new es.OrderItem { ProductVariantID = 2, UnitPrice = 0m, Quantity = 1, IsAddOnMaterial = true };

        OrderItemPricing.ApplyLoyaltyDiscount([line, other, material], 20_000m, "VND");

        Assert.Equal(10_000m, line.LoyaltyDiscountAmount);
        Assert.Equal(5_000m, line.AddOns.Single().LoyaltyDiscountAmount);
        Assert.Equal(5_000m, other.LoyaltyDiscountAmount);
        Assert.Equal(0m, material.LoyaltyDiscountAmount);
        Assert.Equal(45_000m, OrderItemPricing.PaidAddOnAmount(line.AddOns.Single()));
        Assert.True(material.IsFreeLine);
    }
}
