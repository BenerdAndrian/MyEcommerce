using System.Net;
using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// 2026-11-05 (góp ý của user trên trang sản phẩm "Mì SiuKay"):
// - từng phiên bản báo còn hàng / hết hàng ngay trên trang sản phẩm (không đợi tới trang thanh toán);
// - user 2026-11-06: bán online không bao giờ chỉ có nhận tại cửa hàng — hàng chỉ còn ở kho cửa hàng (không giao được) là hết hàng
//   online; nhận tại cửa hàng là lựa chọn thêm khi hàng giao được, theo công tắc Pickup.OnlineEnabled;
// - thông số đóng gói cấp sản phẩm (không có spec riêng của phiên bản) dùng được khi giao hàng;
// - "Đặt chính" ảnh sản phẩm qua API thật; mã vạch có sẵn nhập ngay khi tạo sản phẩm.
public class ProductPagePurchaseWorkflowTests
{
    private const int AdminId = 1;
    private const int CustomerId = 3;
    private const int ProductId = 1;     // seed: variant 1 (kho 1, 50 cái) và variant 2 (kho 1, 30 cái)
    private const int PickupOnlyVariant = 1;
    private const int DeliveryVariant = 2;
    private const int PickupWarehouse = 2;

    private static IProductVariantService Variants(IServiceProvider sp) => sp.GetRequiredService<IProductVariantService>();
    private static ICheckoutService Checkout(IServiceProvider sp) => sp.GetRequiredService<ICheckoutService>();

    // Kho 2 = cửa hàng, không có phương thức vận chuyển (bán tại quầy + nhận tại cửa hàng); variant 1 chỉ còn ở kho 2
    private static async Task<AppHarness> StoreOnlyStockAsync()
    {
        var app = new AppHarness();
        await using (var db = app.CreateDbContext())
        {
            await TestFixtures.AddShippingConfigAsync(db);
            await db.Set<WarehouseShippingMethod>().Where(x => x.WarehouseId == PickupWarehouse).ExecuteDeleteAsync();
            await db.Set<es.Stock>().Where(x => x.ProductVariantID == PickupOnlyVariant).ExecuteDeleteAsync();
            db.Add(new es.Stock { ProductVariantID = PickupOnlyVariant, WarehouseID = PickupWarehouse, OnHand = 10, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IStoreService>().CreateAsync(
            new StoreUpsertDto { Code = "CH-01", Name = "Cửa hàng", WarehouseId = PickupWarehouse }));
        app.ActAs(CustomerId, "Customer");
        return app;
    }

    [Fact]
    public async Task Each_variant_reports_delivery_pickup_or_out_of_stock_on_the_product_page()
    {
        await using var app = await StoreOnlyStockAsync();

        var variants = (await app.RunAsync(sp => Variants(sp).GetByProductIdAsync(ProductId))).ToDictionary(x => x.ProductVariantID);
        Assert.Equal((false, false, true), (variants[PickupOnlyVariant].OnStock, variants[PickupOnlyVariant].DeliveryAvailable, variants[PickupOnlyVariant].PickupAvailable));
        Assert.Equal((true, true, false), (variants[DeliveryVariant].OnStock, variants[DeliveryVariant].DeliveryAvailable, variants[DeliveryVariant].PickupAvailable));

        // Hàng đã giữ hết = không còn bán được
        await using (var db = app.CreateDbContext())
            await db.Set<es.Stock>().Where(x => x.ProductVariantID == DeliveryVariant)
                .ExecuteUpdateAsync(x => x.SetProperty(s => s.ReservedQuantity, s => s.OnHand));
        variants = (await app.RunAsync(sp => Variants(sp).GetByProductIdAsync(ProductId))).ToDictionary(x => x.ProductVariantID);
        Assert.False(variants[DeliveryVariant].OnStock);

        // Checkout dùng đúng luật đó: hết hàng → lỗi ngay khi tạo phiên
        await Assert.ThrowsAsync<BadRequestException>(() =>
            app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(DeliveryVariant, new CheckoutItemDto { Quantity = 1 })));
    }

    [Fact]
    public async Task Stock_only_at_a_store_is_out_of_stock_online_never_pickup_only()
    {
        await using var app = await StoreOnlyStockAsync();

        var error = await Assert.ThrowsAsync<BadRequestException>(() =>
            app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(PickupOnlyVariant, new CheckoutItemDto { Quantity = 1 })));
        Assert.Equal(VariantPurchaseAvailability.OnlineOutOfStockMessage, error.Message);
    }

    [Fact]
    public async Task Pickup_is_an_extra_option_for_deliverable_goods_and_follows_the_shop_switch()
    {
        await using var app = await StoreOnlyStockAsync();
        // Phiên bản 2: 30 cái ở kho giao hàng 1 + 5 cái ở cửa hàng
        await using (var db = app.CreateDbContext())
        {
            db.Add(new es.Stock { ProductVariantID = DeliveryVariant, WarehouseID = PickupWarehouse, OnHand = 5, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }

        var variant = (await app.RunAsync(sp => Variants(sp).GetByProductIdAsync(ProductId))).Single(x => x.ProductVariantID == DeliveryVariant);
        Assert.Equal((true, true, true), (variant.OnStock, variant.DeliveryAvailable, variant.PickupAvailable));

        var checkout = await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(DeliveryVariant, new CheckoutItemDto { Quantity = 2 }));
        Assert.Equal(FulfilmentMethod.Delivery, checkout.FulfilmentMethod);
        var store = Assert.Single(await app.RunAsync(sp => Checkout(sp).GetPickupStoresAsync(checkout.CheckoutSessionId)));
        var pickup = await app.RunAsync(sp => Checkout(sp).ChangeFulfilmentAsync(checkout.CheckoutSessionId,
            new ChangeCheckoutFulfilmentRequest { Method = FulfilmentMethod.StorePickup, StoreId = store.StoreId, ContactName = "Khách", ContactPhone = "0901234567" }));
        Assert.Equal(FulfilmentMethod.StorePickup, pickup.FulfilmentMethod);

        // Shop tắt công tắc → chỉ giao tận nơi: không còn cửa hàng để chọn, trang sản phẩm không báo nhận tại cửa hàng
        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => sp.GetRequiredService<IBusinessSettingsService>().UpdateAsync(BusinessSettingKeys.PickupOnlineEnabled, 0, "chỉ giao"));
        app.ActAs(CustomerId, "Customer");
        var again = await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(DeliveryVariant, new CheckoutItemDto { Quantity = 1 }));
        Assert.Empty(await app.RunAsync(sp => Checkout(sp).GetPickupStoresAsync(again.CheckoutSessionId)));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Checkout(sp).ChangeFulfilmentAsync(again.CheckoutSessionId,
            new ChangeCheckoutFulfilmentRequest { Method = FulfilmentMethod.StorePickup, StoreId = store.StoreId, ContactName = "Khách", ContactPhone = "0901234567" })));
        variant = (await app.RunAsync(sp => Variants(sp).GetByProductIdAsync(ProductId))).Single(x => x.ProductVariantID == DeliveryVariant);
        Assert.Equal((true, false), (variant.OnStock, variant.PickupAvailable));
    }

    [Fact]
    public async Task Product_level_packaging_spec_is_used_when_the_variant_has_none()
    {
        await using var app = new AppHarness();
        await using (var db = app.CreateDbContext())
        {
            await TestFixtures.AddShippingConfigAsync(db, ShippingFixture.All & ~ShippingFixture.PackagingSpecs);
            db.Add(new PackagingSpec { ProductId = ProductId, Quantity = 1, Weight = 128m, Length = 15m, Width = 15m, Height = 4m, IsActive = true });
            await db.SaveChangesAsync();
        }
        app.ActAs(CustomerId, "Customer");

        // Trước đây: phân bổ kho giao hàng gửi ProductId = 0 → "Sản phẩm này chưa được cấu hình thông số đóng gói."
        var checkout = await app.RunAsync(sp => Checkout(sp).CheckoutItemAsync(PickupOnlyVariant, new CheckoutItemDto { Quantity = 2 }));

        Assert.Equal(FulfilmentMethod.Delivery, checkout.FulfilmentMethod);
        Assert.True(checkout.TotalShippingFee > 0);
        Assert.Equal(2 * 128m, app.Carrier.RateRequests.Last().ParcelSpec.Sum(x => x.TotalWeight));
    }

    [Fact]
    public async Task Admin_sets_the_primary_image_through_the_real_endpoint()
    {
        await using var app = await AppHarness.StartHttpAsync();
        int imageId;
        await using (var db = app.CreateDbContext())
        {
            var image = new ef.ProductImage { ProductID = ProductId, ImageUrl = "https://placehold.co/1", PublicId = "test/second", IsPrimary = false, DisplayOrder = 2 };
            db.Add(image);
            await db.SaveChangesAsync();
            imageId = image.Id;
        }
        Assert.NotEqual(ProductId, imageId);
        app.ActAs(AdminId, "Admin");

        var response = await app.Http.PatchAsync($"api/ProductImage/{ProductId}/{imageId}/primary", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await using (var db = app.CreateDbContext())
        {
            var primary = await db.Set<ef.ProductImage>().Where(x => x.ProductID == ProductId && x.IsPrimary).Select(x => x.Id).ToListAsync();
            Assert.Equal([imageId], primary);
        }
        Assert.Empty(app.ServerErrors.Errors);
    }

    [Fact]
    public async Task A_product_created_with_its_printed_barcode_keeps_it_on_the_default_variant()
    {
        await using var app = new AppHarness();
        app.ActAs(AdminId, "Admin");
        CreateProductDto Dto(string? barcode, bool hasOptions = false) => new()
        {
            ProductName = "Mì gói", Description = "", CategoryID = 1, HasOptions = hasOptions,
            Price = hasOptions ? null : 12_000m, Barcode = barcode
        };
        var products = (IServiceProvider sp) => sp.GetRequiredService<IProductService>();

        var created = await app.RunAsync(sp => products(sp).CreateProduct(Dto(" 8934563138165 ")));

        await using (var db = app.CreateDbContext())
            Assert.Equal("8934563138165", (await db.Set<ProductVariants>().SingleAsync(x => x.Id == created.DefaultVariantId)).Barcode);
        // Sai số kiểm tra / sản phẩm có tùy chọn (mã theo từng phiên bản) → 400; trùng mã của sản phẩm khác → 409
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => products(sp).CreateProduct(Dto("8934563138166"))));
        await Assert.ThrowsAsync<ConflictException>(() => app.RunAsync(sp => products(sp).CreateProduct(Dto("8934563138165"))));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => products(sp).CreateProduct(Dto("8934563138165", hasOptions: true))));
    }

    [Fact]
    public void Purchase_rule_needs_free_stock_in_a_delivery_warehouse()
    {
        var result = VariantPurchaseRules.Resolve(
            [1, 2, 3, 4],
            [(1, 10, 3), (2, 20, 1), (3, 10, 0), (4, 30, 5)],
            deliveryWarehouseIds: new HashSet<int> { 10 },
            pickupWarehouseIds: new HashSet<int> { 20 });

        Assert.Equal(new VariantPurchaseOptions(true, false), result[1]);
        Assert.Equal(new VariantPurchaseOptions(false, true), result[2]);
        Assert.False(result[2].OnStock);   // chỉ còn ở cửa hàng = hết hàng online
        Assert.False(result[3].OnStock);   // còn dòng tồn nhưng 0 cái
        Assert.False(result[4].OnStock);   // kho không giao, không phải cửa hàng
    }

    [Fact]
    public void Online_order_needs_the_full_quantity_in_delivery_warehouses_summed_across_them()
    {
        var stocks = new[] { (1, 10, 3), (1, 11, 2), (1, 20, 50), (2, 10, 1) };
        var delivery = new HashSet<int> { 10, 11 };

        Assert.Null(VariantPurchaseRules.FirstUndeliverable(new Dictionary<int, int> { [1] = 5, [2] = 1 }, stocks, delivery));
        // 6 > 3 + 2 ở kho giao hàng; 50 cái ở cửa hàng không tính
        Assert.Equal(1, VariantPurchaseRules.FirstUndeliverable(new Dictionary<int, int> { [1] = 6 }, stocks, delivery));
        Assert.Equal(3, VariantPurchaseRules.FirstUndeliverable(new Dictionary<int, int> { [3] = 1 }, stocks, delivery));
    }
}
