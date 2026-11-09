using backend.Tests.Infrastructure;
using Ecommerce.Application.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace backend.Tests.Workflows;

// Policy 8: timeout thanh toán online là cấu hình admin (validation + audit), chốt vào đơn lúc tạo
public class BusinessSettingsWorkflowTests
{
    private const int AdminId = 1;
    private const int CustomerId = 3;

    private static IBusinessSettingsService Settings(IServiceProvider sp) => sp.GetRequiredService<IBusinessSettingsService>();

    [Fact]
    public async Task Defaults_are_the_confirmed_policy_values()
    {
        await using var app = new AppHarness();

        Assert.Equal(60, await app.RunAsync(sp => Settings(sp).GetIntAsync(BusinessSettingKeys.UnpaidOnlineOrderTimeoutMinutes)));
        Assert.Equal(15, await app.RunAsync(sp => Settings(sp).GetIntAsync(BusinessSettingKeys.AfterSalesRequestWindowDays)));
        Assert.Equal(6, await app.RunAsync(sp => Settings(sp).GetIntAsync(BusinessSettingKeys.AfterSalesReturnHandoverDays)));

        var all = await app.RunAsync(sp => Settings(sp).GetAllAsync());
        Assert.All(all, x => Assert.False(x.IsOverridden));
    }

    // Gói chỉ bán online không thấy cài đặt của bán tại cửa hàng; module đăng ký nhóm nào thì nhóm đó hiện
    [Fact]
    public async Task In_store_setting_groups_are_listed_only_when_their_module_registers_them()
    {
        static bool InStore(BusinessSettingDto x) => OptionalSettingGroup.InStore.Contains(OptionalSettingGroup.PrefixOf(x.Key));

        await using (var online = AppHarness.WithServices(null, s => s.RemoveAll<OptionalSettingGroup>()))
        {
            var all = await online.RunAsync(sp => Settings(sp).GetAllAsync());
            Assert.DoesNotContain(all, InStore);
            Assert.Contains(all, x => x.Key == BusinessSettingKeys.UnpaidOnlineOrderTimeoutMinutes);
            // Giá trị mặc định vẫn đọc được (lõi không phụ thuộc màn cài đặt)
            Assert.Equal(1, await online.RunAsync(sp => Settings(sp).GetIntAsync(BusinessSettingKeys.DineInSplitEvenlyEnabled)));
        }

        await using var withPos = AppHarness.WithServices(null, s =>
        {
            s.RemoveAll<OptionalSettingGroup>();
            s.AddSingleton(new OptionalSettingGroup("Pos"));
        });
        var listed = (await withPos.RunAsync(sp => Settings(sp).GetAllAsync())).Where(InStore).Select(x => OptionalSettingGroup.PrefixOf(x.Key)).Distinct();
        Assert.Equal(["Pos"], listed);
    }

    [Fact]
    public async Task Update_is_validated_and_audited()
    {
        await using var app = new AppHarness();
        app.ActAs(AdminId, "Admin");
        const string key = BusinessSettingKeys.UnpaidOnlineOrderTimeoutMinutes;

        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Settings(sp).UpdateAsync("Unknown.Key", 1, "test")));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Settings(sp).UpdateAsync(key, 0, "quá nhỏ")));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Settings(sp).UpdateAsync(key, 30, " ")));

        var dto = await app.RunAsync(sp => Settings(sp).UpdateAsync(key, 30, "Khuyến mãi flash sale"));
        Assert.True(dto.IsOverridden);
        Assert.Equal(30, dto.Value);

        // Cùng giá trị: không tạo audit trùng
        await app.RunAsync(sp => Settings(sp).UpdateAsync(key, 30, "Lặp lại"));
        await app.RunAsync(sp => Settings(sp).UpdateAsync(key, 45, "Điều chỉnh"));

        var history = await app.RunAsync(sp => Settings(sp).GetHistoryAsync(key));
        Assert.Equal(2, history.Count);
        Assert.Equal(("30", "45", AdminId), (history[0].OldValue, history[0].NewValue, history[0].ChangedByUserId));
        Assert.Equal(await TestFixtures.UserNameAsync(app, AdminId), history[0].ChangedByUserName);
        Assert.Equal((null, "30"), (history[1].OldValue, history[1].NewValue));
        Assert.Equal(45, await app.RunAsync(sp => Settings(sp).GetIntAsync(key)));
    }

    [Fact]
    public async Task Online_order_gets_its_payment_deadline_at_placement_and_later_changes_do_not_move_it()
    {
        await using var app = new AppHarness();
        await using (var db = app.CreateDbContext())
            await TestFixtures.AddShippingConfigAsync(db);

        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => Settings(sp).UpdateAsync(BusinessSettingKeys.UnpaidOnlineOrderTimeoutMinutes, 30, "test"));

        app.ActAs(CustomerId, "Customer");
        await app.RunAsync(sp => sp.GetRequiredService<ICartService>().SelectCartItemsAsync([1, 2], []));
        var checkout = await app.RunAsync(sp => sp.GetRequiredService<ICheckoutService>().CheckoutMyCartAsync());
        var placed = await app.RunAsync(sp => sp.GetRequiredService<IOrderService>().PlaceOrderAsync(checkout.CheckoutSessionId.ToString()));

        app.ActAs(AdminId, "Admin");
        await app.RunAsync(sp => Settings(sp).UpdateAsync(BusinessSettingKeys.UnpaidOnlineOrderTimeoutMinutes, 120, "test"));

        await using (var db = app.CreateDbContext())
        {
            var order = await db.Orders.AsNoTracking().SingleAsync(x => x.Id == placed.OrderId);
            Assert.NotNull(order.PaymentExpiresAt);
            Assert.Equal(order.CreatedAt.AddMinutes(30), order.PaymentExpiresAt);

            // Snapshot tiền thực trả theo item (policy 5.2/6) cộng lại đúng bằng số của đơn
            var items = await db.OrderItems.AsNoTracking().Where(x => x.OrderID == order.Id).ToListAsync();
            Assert.Equal(order.ShippingFee, items.Sum(x => x.ShippingFeeAmount));
            Assert.Equal(order.DiscountAmount, items.Sum(x => x.ProductDiscountAmount + x.ShippingDiscountAmount + x.OrderShippingDiscountAmount));
            Assert.Equal(order.TotalAmount, items.Sum(x => OrderItemPricing.PaidProductAmount(x) + OrderItemPricing.PaidShippingAmount(x)));

            // Phí ship theo item khớp phần đã chia xuống warehouse item (cùng nguồn decision 6)
            var warehouseItems = await db.Set<OrderWarehouseItem>().AsNoTracking()
                .Where(x => x.OrderItem.OrderID == order.Id).ToListAsync();
            foreach (var item in items.Where(x => !x.IsGift))
            {
                var parts = warehouseItems.Where(x => x.OrderItemId == item.Id).ToList();
                Assert.Equal(item.ShippingFeeAmount, parts.Sum(x => x.CheckoutShippingFee));
                Assert.Equal(OrderItemPricing.PaidShippingAmount(item), parts.Sum(x => x.CheckoutShippingFee - x.CheckoutShippingDiscount));
            }
        }
    }
}
