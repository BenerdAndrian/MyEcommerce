using es;

namespace backend.Tests.Promotions;

public class OrderItemLifecycleRulesTests
{
    private static readonly DateTime Now = new(2026, 10, 13, 8, 0, 0, DateTimeKind.Utc);

    private static OrderItem Item(int id = 1, int quantity = 2) => new() { Id = id, Quantity = quantity };

    [Fact]
    public void Item_is_delivered_only_when_full_quantity_is_in_delivered_parcels()
    {
        var item = Item(quantity: 3);

        Assert.False(OrderItemLifecycleRules.IsFullyDelivered(item, [(1, 2, true), (1, 1, false)]));
        Assert.True(OrderItemLifecycleRules.IsFullyDelivered(item, [(1, 2, true), (1, 1, true), (2, 5, true)]));
    }

    [Fact]
    public void Delivery_opens_a_five_day_window_once()
    {
        var item = Item();

        OrderItemLifecycleRules.MarkDelivered(item, Now, 5);
        OrderItemLifecycleRules.MarkDelivered(item, Now.AddDays(3), 5);

        Assert.Equal(OrderItemReceiptStatus.Delivered, item.ReceiptStatus);
        Assert.Equal(Now, item.DeliveredAt);
        Assert.Equal(Now.AddDays(5), item.AfterSalesDeadline);
    }

    [Fact]
    public void After_sales_allowed_only_for_delivered_unconfirmed_items_within_window()
    {
        var item = Item();
        Assert.Throws<BadRequestException>(() => OrderItemLifecycleRules.EnsureAfterSalesAllowed(item, Now));

        OrderItemLifecycleRules.MarkDelivered(item, Now, 5);
        OrderItemLifecycleRules.EnsureAfterSalesAllowed(item, Now.AddDays(4));
        Assert.Throws<BadRequestException>(() => OrderItemLifecycleRules.EnsureAfterSalesAllowed(item, Now.AddDays(5).AddSeconds(1)));

        OrderItemLifecycleRules.ConfirmReceipt(item, Now.AddDays(1), hasOpenAfterSale: false);
        Assert.Throws<BadRequestException>(() => OrderItemLifecycleRules.EnsureAfterSalesAllowed(item, Now.AddDays(2)));
    }

    [Fact]
    public void Gifts_have_no_after_sales()
    {
        var gift = Item();
        gift.IsGift = true;
        OrderItemLifecycleRules.MarkDelivered(gift, Now, 5);

        Assert.Throws<BadRequestException>(() => OrderItemLifecycleRules.EnsureAfterSalesAllowed(gift, Now));
    }

    [Fact]
    public void Confirmation_is_rejected_while_an_after_sale_is_open_and_is_idempotent()
    {
        var item = Item();
        Assert.Throws<BadRequestException>(() => OrderItemLifecycleRules.ConfirmReceipt(item, Now, false));

        OrderItemLifecycleRules.MarkDelivered(item, Now, 5);
        Assert.Throws<BadRequestException>(() => OrderItemLifecycleRules.ConfirmReceipt(item, Now, true));

        OrderItemLifecycleRules.ConfirmReceipt(item, Now.AddHours(1), false);
        OrderItemLifecycleRules.ConfirmReceipt(item, Now.AddHours(2), false);

        Assert.Equal(OrderItemReceiptStatus.Confirmed, item.ReceiptStatus);
        Assert.Equal(Now.AddHours(1), item.ReceiptConfirmedAt);
    }

    [Fact]
    public void Auto_confirm_waits_for_deadline_and_for_open_after_sales_to_close()
    {
        var item = Item();
        OrderItemLifecycleRules.MarkDelivered(item, Now, 5);

        Assert.False(OrderItemLifecycleRules.TryAutoConfirm(item, Now.AddDays(4), false));
        // Rejected/failed request resolved after the deadline: final at resolution time
        Assert.False(OrderItemLifecycleRules.TryAutoConfirm(item, Now.AddDays(6), hasOpenAfterSale: true));
        Assert.True(OrderItemLifecycleRules.TryAutoConfirm(item, Now.AddDays(7), false));

        Assert.Equal(OrderItemReceiptStatus.AutoConfirmed, item.ReceiptStatus);
        Assert.Equal(Now.AddDays(7), item.ReceiptConfirmedAt);
    }

    [Fact]
    public void Returns_accumulate_and_cannot_exceed_quantity()
    {
        var item = Item(quantity: 2);
        OrderItemLifecycleRules.MarkDelivered(item, Now, 5);

        OrderItemLifecycleRules.RecordReturn(item, 1);
        Assert.Equal(OrderItemReceiptStatus.Delivered, item.ReceiptStatus);

        OrderItemLifecycleRules.RecordReturn(item, 1);
        Assert.Equal(OrderItemReceiptStatus.Returned, item.ReceiptStatus);

        Assert.Throws<BadRequestException>(() => OrderItemLifecycleRules.RecordReturn(item, 1));
    }

    [Fact]
    public void Decision_keeps_until_all_covered_items_are_final()
    {
        var a = Item(1);
        var b = Item(2);
        a.ReceiptStatus = OrderItemReceiptStatus.Confirmed;
        b.ReceiptStatus = OrderItemReceiptStatus.Delivered;

        Assert.Equal(PromotionUsageDecision.Keep, OrderItemLifecycleRules.Decide([a, b], new HashSet<int>()));

        b.ReceiptStatus = OrderItemReceiptStatus.AutoConfirmed;
        Assert.Equal(PromotionUsageDecision.Keep, OrderItemLifecycleRules.Decide([a, b], new HashSet<int> { 2 }));
        Assert.Equal(PromotionUsageDecision.Consume, OrderItemLifecycleRules.Decide([a, b], new HashSet<int>()));
    }

    [Fact]
    public void Decision_releases_only_when_everything_covered_was_returned()
    {
        var a = Item(1, 1);
        var b = Item(2, 2);
        a.ReturnedQuantity = 1; a.ReceiptStatus = OrderItemReceiptStatus.Returned;
        b.ReturnedQuantity = 1; b.ReceiptStatus = OrderItemReceiptStatus.AutoConfirmed;

        Assert.Equal(PromotionUsageDecision.Consume, OrderItemLifecycleRules.Decide([a, b], new HashSet<int>()));

        b.ReturnedQuantity = 2; b.ReceiptStatus = OrderItemReceiptStatus.Returned;
        Assert.Equal(PromotionUsageDecision.Release, OrderItemLifecycleRules.Decide([a, b], new HashSet<int>()));
    }
}
