using Ecommerce.Application.Interfaces.Services;
using backend.Tests.Infrastructure;
using ef;
using es;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// s15 (user duyệt 2026-10-20): API frontend cần mà backend chưa có — chi tiết đơn của khách, hàng đợi đơn của kho,
// kho xem tồn kho kho mình, danh sách đơn/user/sản phẩm có phân trang + lọc, ngừng bán sản phẩm/variant.
public class FrontendApiGapTests
{
    private const int AdminId = 1;
    private const int OtherCustomerId = 2;
    private const int CustomerId = 3;
    private const int WarehouseRoleId = 4;

    private static IOrderService Orders(IServiceProvider sp) => sp.GetRequiredService<IOrderService>();
    private static IPackingService Packing(IServiceProvider sp) => sp.GetRequiredService<IPackingService>();
    private static IProductService Products(IServiceProvider sp) => sp.GetRequiredService<IProductService>();

    // User 2 thành nhân viên kho chỉ được giao kho `warehouseId`
    private static async Task MakeWarehouseStaffAsync(AppHarness app, int userId, int warehouseId)
    {
        await using var db = app.CreateDbContext();
        db.Set<UserRole>().Add(new UserRole { UserId = userId, RoleId = WarehouseRoleId, CreatedAt = DateTime.UtcNow });
        db.Set<UserWarehouse>().Add(new UserWarehouse { UserId = userId, WarehouseId = warehouseId, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Customer_order_detail_shows_items_payment_and_shipments_and_hides_other_customers_orders()
    {
        var r = await LabelPurchaseIdempotencyTests.ReadyForLabelAsync();
        await using var app = r.App;

        app.ActAs(CustomerId, "Customer");
        var detail = await app.RunAsync(sp => Orders(sp).GetMyOrderDetailAsync(r.OrderId));

        Assert.Equal(r.OrderId, detail.OrderID);
        Assert.Equal(OrderFulfillmentStatus.PackingConfirmed, detail.OrderFulfillmentStatus);   // kho đã xác nhận đóng gói
        Assert.Equal("VND", detail.Currency);
        Assert.NotEqual(default, detail.CreatedAt);
        Assert.All(detail.OrderItems, x =>
        {
            Assert.False(string.IsNullOrWhiteSpace(x.ProductName));
            Assert.Equal(OrderItemReceiptStatus.AwaitingDelivery, x.ReceiptStatus);
        });

        Assert.NotNull(detail.Payment);
        Assert.True(detail.Payment!.IsOnline);
        Assert.Equal(PaymentStatus.Paid, detail.Payment.Status);
        Assert.Equal(detail.TotalAmount, detail.Payment.Amount);

        var shipment = Assert.Single(detail.Shipments);
        Assert.Equal(r.ShipmentId, shipment.ShipmentId);
        Assert.Equal(1, shipment.WarehouseId);
        Assert.False(string.IsNullOrWhiteSpace(shipment.WarehouseName));
        Assert.True(shipment.ParcelCount > 0);
        Assert.Null(shipment.TrackingCode);   // chưa mua label

        // Đơn của người khác: 404 như không tồn tại
        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Orders(sp).GetMyOrderDetailAsync(r.OrderId)));
    }

    // 2026-11-04: Admin xem chi tiết đơn bất kỳ (màn quản trị đơn), cùng nội dung với trang của khách + tài khoản đặt đơn
    [Fact]
    public async Task Admin_sees_the_same_order_detail_with_the_ordering_account()
    {
        var r = await LabelPurchaseIdempotencyTests.ReadyForLabelAsync();
        await using var app = r.App;
        app.ActAs(CustomerId, "Customer");
        var mine = await app.RunAsync(sp => Orders(sp).GetMyOrderDetailAsync(r.OrderId));

        app.ActAs(AdminId, "Admin");
        var admin = await app.RunAsync(sp => Orders(sp).GetOrderDetailAsync(r.OrderId));
        Assert.Equal(CustomerId, admin.UserId);
        Assert.Equal((mine.TotalAmount, mine.OrderItems.Count, mine.Shipments.Count, mine.Payment!.Status),
            (admin.TotalAmount, admin.OrderItems.Count, admin.Shipments.Count, admin.Payment!.Status));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Orders(sp).GetOrderDetailAsync(999999)));
    }

    [Fact]
    public async Task Admin_order_list_is_paged_and_filtered_in_the_database()
    {
        var r = await LabelPurchaseIdempotencyTests.ReadyForLabelAsync();
        await using var app = r.App;
        app.ActAs(AdminId, "Admin");

        var all = await app.RunAsync(sp => Orders(sp).GetOrdersAsync(new OrderQueryDto { PageSize = 1 }));
        Assert.True(all.TotalItems >= 2);   // seed + đơn vừa đặt
        Assert.Single(all.Items);
        Assert.Equal(r.OrderId, all.Items[0].OrderID);   // mới nhất trước

        var packed = await app.RunAsync(sp => Orders(sp).GetOrdersAsync(new OrderQueryDto { Status = OrderFulfillmentStatus.PackingConfirmed }));
        Assert.Contains(packed.Items, x => x.OrderID == r.OrderId);
        Assert.All(packed.Items, x => Assert.Equal(OrderFulfillmentStatus.PackingConfirmed, x.OrderFulfillmentStatus));

        var byId = await app.RunAsync(sp => Orders(sp).GetOrdersAsync(new OrderQueryDto { Search = r.OrderId.ToString() }));
        Assert.Equal(r.OrderId, Assert.Single(byId.Items).OrderID);

        var other = await app.RunAsync(sp => Orders(sp).GetOrdersAsync(new OrderQueryDto { UserId = OtherCustomerId }));
        Assert.DoesNotContain(other.Items, x => x.OrderID == r.OrderId);

        // Tham số xấu bị chặn thay vì 500 / đọc cả bảng
        var clamped = await app.RunAsync(sp => Orders(sp).GetOrdersAsync(new OrderQueryDto { CurrentPage = -3, PageSize = 100000 }));
        Assert.Equal(1, clamped.CurrentPage);
        Assert.Equal(QueryableExtensions.MaxPageSize, clamped.PageSize);
    }

    [Fact]
    public async Task Warehouse_queue_lists_work_of_assigned_warehouses_only()
    {
        var r = await LabelPurchaseIdempotencyTests.ReadyForLabelAsync();
        await using var app = r.App;

        // Admin xem mọi kho: đơn đã xác nhận + đóng gói xong (chưa label) nằm trong hàng đợi mặc định
        app.ActAs(AdminId, "Admin");
        var adminQueue = await app.RunAsync(sp => Packing(sp).GetWarehouseOrdersAsync(new WarehouseOrderQueryDto(), default));
        var row = Assert.Single(adminQueue.Items, x => x.OrderId == r.OrderId);
        Assert.Equal(1, row.WarehouseId);
        Assert.Equal(OrderWarehouseStatus.PackingConfirmed, row.Status);
        Assert.Equal(1, row.ShipmentsWithoutLabel);

        // Nhân viên kho 2 không thấy việc của kho 1, hỏi thẳng kho 1 → 403
        await MakeWarehouseStaffAsync(app, OtherCustomerId, warehouseId: 2);
        app.ActAs(OtherCustomerId, "Warehouse");
        var otherQueue = await app.RunAsync(sp => Packing(sp).GetWarehouseOrdersAsync(new WarehouseOrderQueryDto(), default));
        Assert.DoesNotContain(otherQueue.Items, x => x.OrderId == r.OrderId);
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            app.RunAsync(sp => Packing(sp).GetWarehouseOrdersAsync(new WarehouseOrderQueryDto { WarehouseId = 1 }, default)));

        // Mua label xong: rời hàng đợi mặc định, vẫn xem được khi lọc LabelPurchased
        await app.ActAsAdminOperatorAsync(AdminId);
        await app.RunAsync(sp => Packing(sp).BuyLabelAsync(r.ShipmentId, r.RateId, default));
        var afterLabel = await app.RunAsync(sp => Packing(sp).GetWarehouseOrdersAsync(new WarehouseOrderQueryDto(), default));
        Assert.DoesNotContain(afterLabel.Items, x => x.OrderId == r.OrderId);
        var purchased = await app.RunAsync(sp => Packing(sp).GetWarehouseOrdersAsync(
            new WarehouseOrderQueryDto { Statuses = [OrderWarehouseStatus.LabelPurchased] }, default));
        Assert.Contains(purchased.Items, x => x.OrderId == r.OrderId);
    }

    [Fact]
    public async Task Warehouse_staff_see_stock_of_their_warehouses_only()
    {
        await using var app = new AppHarness();
        await MakeWarehouseStaffAsync(app, OtherCustomerId, warehouseId: 1);
        app.ActAs(OtherCustomerId, "Warehouse");

        var all = await app.RunAsync(sp => sp.GetRequiredService<IInventoryService>().GetAllAsync());
        Assert.NotEmpty(all);
        Assert.All(all, x => Assert.Equal(1, x.WarehouseID));
        // 2026-11-05: danh sách chung (màn Tồn kho của nhân viên kho) cũng kèm tên kho + tên hàng
        Assert.All(all, x => Assert.False(string.IsNullOrEmpty(x.WarehouseName) || string.IsNullOrEmpty(x.ProductName)));

        var rows = await app.RunAsync(sp => sp.GetRequiredService<IInventoryService>().GetByWarehouseIdAsync(1));
        Assert.NotEmpty(rows);
        // 2026-11-04: trước SKU / tên kho rỗng (không nạp phiên bản, kho); nay kèm tên sản phẩm
        Assert.All(rows, x => Assert.False(string.IsNullOrEmpty(x.ProductVariantName) || string.IsNullOrEmpty(x.WarehouseName) || string.IsNullOrEmpty(x.ProductName)));
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => sp.GetRequiredService<IInventoryService>().GetByWarehouseIdAsync(2)));

        // Variant 3 chỉ có tồn ở kho 2 → danh sách theo variant rỗng với nhân viên kho 1
        Assert.Empty(await app.RunAsync(sp => sp.GetRequiredService<IInventoryService>().GetByProductVariantIdAsync(3)));

        int stockInWarehouse2;
        await using (var db = app.CreateDbContext())
            stockInWarehouse2 = (await db.Set<Stock>().FirstAsync(x => x.WarehouseID == 2)).Id;
        await Assert.ThrowsAsync<ForbiddenException>(() => app.RunAsync(sp => sp.GetRequiredService<IInventoryService>().GetByIdAsync(stockInWarehouse2)));

        // Admin vẫn thấy mọi kho
        app.ActAs(AdminId, "Admin");
        var adminAll = await app.RunAsync(sp => sp.GetRequiredService<IInventoryService>().GetAllAsync());
        Assert.Contains(adminAll, x => x.WarehouseID == 2);
    }

    [Fact]
    public async Task Product_list_pages_filters_sorts_and_hides_products_that_are_not_for_sale()
    {
        await using var app = new AppHarness();
        int brandId;
        await using (var db = app.CreateDbContext())
        {
            var brand = new Brand { BrandName = "Hãng thử", Description = "d" };
            db.Set<Brand>().Add(brand);
            await db.SaveChangesAsync();
            brandId = brand.Id;
        }
        app.ActAs(AdminId, "Admin");
        var hidden = await app.RunAsync(sp => Products(sp).CreateProduct(new CreateProductDto
            { ProductName = "Sắp ra mắt", Description = "d", CategoryID = 1, BrandId = brandId, IsActive = false, HasOptions = true }));
        var shown = await app.RunAsync(sp => Products(sp).CreateProduct(new CreateProductDto
            { ProductName = "Mặc định đang bán", Description = "d", CategoryID = 1, HasOptions = true }));
        Assert.True(shown.IsActive);   // trước s15: sản phẩm tạo qua API luôn IsActive = false
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Products(sp).CreateProduct(new CreateProductDto
            { ProductName = "Brand lạ", Description = "d", CategoryID = 1, BrandId = 999 })));

        // Khách (và ẩn danh) không thấy sản phẩm ngừng bán, kể cả mở chi tiết
        app.ActAs(CustomerId, "Customer");
        var publicList = await app.RunAsync(sp => Products(sp).GetProductsAsync(new ProductQueryDto { PageSize = 100 }));
        Assert.DoesNotContain(publicList.Items, x => x.ProductID == hidden.ProductID);
        Assert.Contains(publicList.Items, x => x.ProductID == shown.ProductID);
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Products(sp).GetProductById(hidden.ProductID)));

        // Phân trang
        var page1 = await app.RunAsync(sp => Products(sp).GetProductsAsync(new ProductQueryDto { PageSize = 2 }));
        var page2 = await app.RunAsync(sp => Products(sp).GetProductsAsync(new ProductQueryDto { PageSize = 2, CurrentPage = 2 }));
        Assert.Equal(2, page1.Items.Count);
        Assert.Equal(publicList.TotalItems, page1.TotalItems);
        Assert.Empty(page1.Items.Select(x => x.ProductID).Intersect(page2.Items.Select(x => x.ProductID)));

        // Lọc danh mục + giá, sắp theo giá tăng dần (sản phẩm chưa có variant xếp cuối)
        var byPrice = await app.RunAsync(sp => Products(sp).GetProductsAsync(new ProductQueryDto { CategoryId = 1, SortBy = "price", PageSize = 100 }));
        Assert.All(byPrice.Items, x => Assert.Equal(1, x.CategoryID));
        var priced = byPrice.Items.Where(x => x.MinPrice > 0).Select(x => x.MinPrice).ToList();
        Assert.Equal(priced.OrderBy(x => x), priced);
        Assert.Equal(shown.ProductID, byPrice.Items.Last().ProductID);

        var cheapOnly = await app.RunAsync(sp => Products(sp).GetProductsAsync(new ProductQueryDto { MaxPrice = 18000000m, PageSize = 100 }));
        Assert.All(cheapOnly.Items, x => Assert.True(x.MinPrice <= 18000000m));
        Assert.Contains(cheapOnly.Items, x => x.ProductID == 2);      // variant 17 990 000
        Assert.DoesNotContain(cheapOnly.Items, x => x.ProductID == 1); // rẻ nhất 18 990 000

        var search = await app.RunAsync(sp => Products(sp).GetProductsAsync(new ProductQueryDto { Search = "iPhone" }));
        Assert.Equal(1, Assert.Single(search.Items).ProductID);

        // Admin thấy cả sản phẩm ngừng bán và lọc được theo trạng thái
        app.ActAs(AdminId, "Admin");
        var inactive = await app.RunAsync(sp => Products(sp).GetProductsAsync(new ProductQueryDto { IsActive = false, PageSize = 100 }));
        Assert.Equal(hidden.ProductID, Assert.Single(inactive.Items).ProductID);
        Assert.Equal(brandId, Assert.Single(inactive.Items).BrandId);
    }

    [Fact]
    public async Task Products_or_variants_taken_off_sale_cannot_be_added_to_cart_or_bought()
    {
        await using var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);

        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => Products(sp).SetProductActiveAsync(1, false));

        app.ActAs(CustomerId, "Customer");
        var addError = await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp =>
            sp.GetRequiredService<ICartService>().AddItemToCartAsync(new AddToCartDto { ProductVariantId = 1, Quantity = 1 })));
        Assert.Equal(ProductAvailability.NotSellableMessage, addError.Message);
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp =>
            sp.GetRequiredService<ICheckoutService>().CheckoutItemAsync(1, new CheckoutItemDto { Quantity = 1 })));

        // Đã có trong giỏ trước khi ngừng bán (cart item seed 1, 2 = variant của sản phẩm 1) → checkout giỏ từ chối
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutMyCartAsync()));

        // Mở bán lại sản phẩm nhưng ngừng bán riêng variant 1
        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => Products(sp).SetProductActiveAsync(1, true));
        await app.RunAsync(sp => sp.GetRequiredService<IProductVariantService>().SetActiveAsync(1, false));
        app.ActAs(CustomerId, "Customer");
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp =>
            sp.GetRequiredService<ICartService>().AddItemToCartAsync(new AddToCartDto { ProductVariantId = 1, Quantity = 1 })));

        var list = await app.RunAsync(sp => Products(sp).GetProductsAsync(new ProductQueryDto { Search = "iPhone" }));
        Assert.Equal(20990000m, Assert.Single(list.Items).MinPrice);   // chỉ còn variant 2 tính giá
    }

    [Fact]
    public async Task Admin_user_list_is_paged_and_filters_by_effective_role()
    {
        await using var app = new AppHarness();
        await MakeWarehouseStaffAsync(app, OtherCustomerId, warehouseId: 1);
        app.ActAs(AdminId, "Admin");

        var page = await app.RunAsync(sp => sp.GetRequiredService<IUserService>().GetUsers(new UserQueryDto { PageSize = 2 }));
        Assert.Equal(2, page.Items.Count);
        Assert.True(page.TotalItems >= 3);

        // Role hiệu lực gồm cả role thêm (UserRoles), không chỉ role chính
        var staff = await app.RunAsync(sp => sp.GetRequiredService<IUserService>().GetUsers(new UserQueryDto { Role = "Warehouse" }));
        var member = Assert.Single(staff.Items);
        Assert.Equal(OtherCustomerId, member.UserID);
        Assert.Contains("Warehouse", member.Roles);
        Assert.Contains("Customer", member.Roles);

        var admin = await app.RunAsync(sp => sp.GetRequiredService<IUserService>().GetUsers(new UserQueryDto { Search = "admin" }));
        Assert.Contains(admin.Items, x => x.UserID == AdminId);
    }

    // User s15: wishlist, lịch sử hạng, "ai thích sản phẩm" là riêng tư; công khai chỉ số lượng
    [Fact]
    public async Task Wishlists_and_rank_history_are_private_and_only_counts_are_public()
    {
        await using var app = new AppHarness();
        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<IWishlistService>().AddProductToWishlist(new AddWishlistItemDto { ProductId = 1 }));

        Assert.NotNull(await app.RunAsync(sp => sp.GetRequiredService<IWishlistService>().GetWishlistByUserId(CustomerId)));
        Assert.NotNull(await app.RunAsync(sp => sp.GetRequiredService<IRankService>().GetUserRankHistory(CustomerId)));

        app.ActAs(OtherCustomerId, "Customer");
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => sp.GetRequiredService<IWishlistService>().GetWishlistByUserId(CustomerId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => sp.GetRequiredService<IRankService>().GetUserRankHistory(CustomerId)));
        Assert.Equal(1, await app.RunAsync(sp => sp.GetRequiredService<IWishlistService>().CountByProductIdAsync(1)));

        // Admin xem được ai thích sản phẩm — đúng người (trước lọc nhầm theo UserId = productId)
        app.ActAs(AdminId, "Admin");
        var users = await app.RunAsync(sp => sp.GetRequiredService<IWishlistService>().GetUsersByProductId(1));
        Assert.Equal(CustomerId, Assert.Single(users).UserID);
        Assert.NotNull(await app.RunAsync(sp => sp.GetRequiredService<IWishlistService>().GetWishlistByUserId(CustomerId)));
    }
}
