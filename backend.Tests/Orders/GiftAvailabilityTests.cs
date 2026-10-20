using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Orders;

// User s15: checkout báo trước quà hết hàng (đơn vẫn đặt được)
public class GiftAvailabilityTests
{
    [Fact]
    public async Task Checkout_marks_gifts_by_stock_across_warehouses_and_shares_stock_between_gifts_of_the_same_variant()
    {
        await using var app = new AppHarness();
        int onHand;
        await using (var db = app.CreateDbContext())
            onHand = await db.Set<es.Stock>().Where(x => x.ProductVariantID == 1).SumAsync(x => x.OnHand - x.ReservedQuantity);

        var session = new CheckoutSession
        {
            OrderGifted = [new GiftedItem { ProductVariantId = 1, Quantity = onHand }],
            CheckoutItems = [new CheckoutItem { ProductVariantId = 2, CheckoutItemGifted = [new GiftedItem { ProductVariantId = 1, Quantity = 1 }, new GiftedItem { ProductVariantId = 999, Quantity = 1 }] }]
        };

        await app.RunAsync(sp => sp.GetRequiredService<IGiftAvailability>().MarkAsync(session));

        Assert.True(session.OrderGifted![0].IsAvailable);                      // lấy hết tồn
        var itemGifts = session.CheckoutItems[0].CheckoutItemGifted!;
        Assert.False(itemGifts[0].IsAvailable);                               // cùng variant, tồn đã dùng cho quà trước
        Assert.Equal(GiftAvailability.OutOfStockNote, itemGifts[0].Note);
        Assert.False(itemGifts[1].IsAvailable);                               // không có tồn
    }
}
