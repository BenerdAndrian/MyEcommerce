using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Workflows;

// Đổi địa chỉ (s15): phương án + báo giá carrier lập TRƯỚC transaction/khóa đơn, tính cả tồn chính đơn đang giữ
// (StockCredit). Kho không còn hàng trống ngoài phần đơn giữ → vẫn đổi được, tồn giữ không bị nhân đôi/thất thoát.
public class AddressChangeWorkflowTests
{
    private const int CustomerId = 3;

    [Fact]
    public async Task Address_change_replans_with_the_stock_this_order_already_holds()
    {
        await using var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);

        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        var checkout = await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutMyCartAsync());
        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));

        int addressId;
        Dictionary<int, int> reservedBefore;
        int heldBefore;
        await using (var db = app.CreateDbContext())
        {
            addressId = (await db.Set<UserAddress>().AsNoTracking().FirstAsync(x => x.UserId == CustomerId)).Id;

            // Không còn hàng trống: OnHand = phần đang giữ (đơn này + giữ sẵn trong seed)
            var stocks = await db.Stocks.ToListAsync();
            foreach (var stock in stocks)
                stock.OnHand = stock.ReservedQuantity;
            await db.SaveChangesAsync();
            reservedBefore = stocks.ToDictionary(x => x.Id, x => x.ReservedQuantity);
            heldBefore = await HeldAsync(db, placed.OrderId);
        }

        var changed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().ChangeShippingAddressAsync(placed.OrderId, addressId));
        Assert.Equal(placed.TotalAmount, changed.TotalAmount);

        await using (var db = app.CreateDbContext())
        {
            var reservedAfter = await db.Stocks.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.ReservedQuantity);
            Assert.Equal(reservedBefore, reservedAfter);

            Assert.True(heldBefore > 0);
            Assert.Equal(heldBefore, await HeldAsync(db, placed.OrderId));
        }
    }

    private static Task<int> HeldAsync(ef.StoreDbContext db, int orderId) =>
        db.Set<OrderWarehouse>().AsNoTracking()
            .Where(x => x.OrderId == orderId)
            .SelectMany(x => x.Items)
            .SumAsync(x => x.Quantity);

    // s15: PUT api/Order/{id} không đổi địa chỉ; ProvinceID/WardID khác snapshot trước đây bị bỏ qua im lặng → nay 400
    [Fact]
    public async Task Order_update_refuses_a_different_province_or_ward_and_accepts_the_same_ones()
    {
        await using var app = new AppHarness();
        int sameProvince, otherProvince, sameWard;
        await using (var db = app.CreateDbContext())
        {
            await TestFixtures.AddShippingConfigAsync(db);

            // Danh mục tỉnh/phường riêng của test; địa chỉ khách lưu đúng tên đó (như UserAddressService)
            var countryId = (await db.Set<UserAddress>().FirstAsync(x => x.UserId == CustomerId)).CountryId;
            var home = new es.Province { CountryId = countryId, FullName = "Tỉnh Test Một" };
            var other = new es.Province { CountryId = countryId, FullName = "Tỉnh Test Hai" };
            var ward = new es.Ward { Province = home, FullName = "Phường Test Một" };
            db.AddRange(home, other, ward);
            foreach (var address in await db.Set<UserAddress>().Where(x => x.UserId == CustomerId).ToListAsync())
            {
                address.ProvinceName = home.FullName;
                address.WardName = ward.FullName;
            }
            await db.SaveChangesAsync();
            (sameProvince, otherProvince, sameWard) = (home.Id, other.Id, ward.Id);
        }

        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        var checkout = await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutMyCartAsync());
        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));

        es.Order order;
        int paymentMethodId;
        await using (var db = app.CreateDbContext())
        {
            order = await db.Orders.AsNoTracking().SingleAsync(x => x.Id == placed.OrderId);
            paymentMethodId = (await db.Set<es.Payment>().AsNoTracking().SingleAsync(x => x.OrderId == order.Id)).PaymentMethodId;
        }
        Assert.Equal("Tỉnh Test Một", order.ShippingProvinceName);

        UpdateOrderDto Dto(int? province, int? ward) => new()
        {
            ReceiverName = "Người nhận mới",
            ReceiverPhone = order.ReceiverPhone,
            ShippingAddress = order.ShippingAddressDetail,
            CountryName = "Vietnam",
            ProvinceID = province,
            WardID = ward,
            PaymentMethodId = paymentMethodId
        };
        var orders = (IServiceProvider sp) => sp.GetRequiredService<IOrderService>();

        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => orders(sp).UpdateOrderByIdAsync(order.Id, Dto(otherProvince, null))));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => orders(sp).UpdateOrderByIdAsync(order.Id, Dto(null, 999_999))));

        await app.RunAsync(sp => orders(sp).UpdateOrderByIdAsync(order.Id, Dto(sameProvince, sameWard)));
        await using (var db = app.CreateDbContext())
            Assert.Equal("Người nhận mới", (await db.Orders.AsNoTracking().SingleAsync(x => x.Id == order.Id)).ReceiverName);
    }

    [Fact]
    public void Stock_credit_adds_only_what_the_order_holds_in_that_warehouse()
    {
        var credit = new StockCredit([(1, 10, 2), (1, 10, 1), (2, 10, 5)]);

        Assert.Equal(3, credit.AvailableFor(new es.Stock { WarehouseID = 1, ProductVariantID = 10, OnHand = 3, ReservedQuantity = 3 }));
        Assert.Equal(1, credit.AvailableFor(new es.Stock { WarehouseID = 3, ProductVariantID = 10, OnHand = 4, ReservedQuantity = 3 }));
        Assert.Equal(0, StockCredit.None.AvailableFor(new es.Stock { WarehouseID = 1, ProductVariantID = 10, OnHand = 3, ReservedQuantity = 3 }));
    }
}
