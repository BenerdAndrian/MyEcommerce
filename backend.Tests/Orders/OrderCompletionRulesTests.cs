using es;

namespace backend.Tests.Orders;

// Ma trận chuyển trạng thái của policy 7 (Delivered → CustomerReceived → Completed)
public class OrderCompletionRulesTests
{
    private static readonly DateTime Now = new(2026, 10, 14, 8, 0, 0, DateTimeKind.Utc);

    private static Order NewOrder(OrderFulfillmentStatus status, params OrderItem[] items)
    {
        var order = new Order { Id = 1, OrderFulfillmentStatus = status };
        foreach (var item in items) order.OrderItems.Add(item);
        return order;
    }

    private static OrderItem Item(int id, OrderItemReceiptStatus status, int qty = 1, int returned = 0, bool gift = false) =>
        new() { Id = id, Quantity = qty, ReturnedQuantity = returned, ReceiptStatus = status, IsGift = gift };

    [Theory]
    // calculator Delivered → Delivered, hoặc CustomerReceived nếu khách đã xác nhận trước đó
    [InlineData(OrderFulfillmentStatus.OutForDelivery, OrderFulfillmentStatus.Delivered, false, OrderFulfillmentStatus.Delivered)]
    [InlineData(OrderFulfillmentStatus.CustomerReceived, OrderFulfillmentStatus.Delivered, true, OrderFulfillmentStatus.CustomerReceived)]
    // Completed không bị webhook lặp/trễ kéo lùi
    [InlineData(OrderFulfillmentStatus.Completed, OrderFulfillmentStatus.Delivered, true, OrderFulfillmentStatus.Completed)]
    [InlineData(OrderFulfillmentStatus.Completed, OrderFulfillmentStatus.PartiallyReturned, true, OrderFulfillmentStatus.Completed)]
    // Trước giao: giữ kết quả calculator
    [InlineData(OrderFulfillmentStatus.LabelPurchased, OrderFulfillmentStatus.InTransit, false, OrderFulfillmentStatus.InTransit)]
    public void Recalculation_never_completes_and_never_regresses_customer_states(
        OrderFulfillmentStatus current, OrderFulfillmentStatus computed, bool customerReceived, OrderFulfillmentStatus expected)
    {
        var order = NewOrder(current);
        if (customerReceived) order.CustomerReceivedAt = Now;

        Assert.Equal(expected, OrderCompletionRules.ResolveRecalculated(order, computed, Now));
    }

    [Fact]
    public void Delivered_from_carrier_records_delivery_time_once()
    {
        var order = NewOrder(OrderFulfillmentStatus.OutForDelivery);
        OrderCompletionRules.ResolveRecalculated(order, OrderFulfillmentStatus.Delivered, Now);
        OrderCompletionRules.ResolveRecalculated(order, OrderFulfillmentStatus.Delivered, Now.AddHours(1));
        Assert.Equal(Now, order.DeliveredAt);
    }

    [Theory]
    [InlineData(OrderFulfillmentStatus.PendingConfirmation)]
    [InlineData(OrderFulfillmentStatus.Confirmed)]
    [InlineData(OrderFulfillmentStatus.InTransit)]
    [InlineData(OrderFulfillmentStatus.OutForDelivery)]
    [InlineData(OrderFulfillmentStatus.PartiallyDelivered)]
    [InlineData(OrderFulfillmentStatus.Cancelled)]
    public void Customer_cannot_confirm_receipt_before_delivery(OrderFulfillmentStatus status)
    {
        var order = NewOrder(status);
        Assert.Throws<BadRequestException>(() => OrderCompletionRules.MarkCustomerReceived(order, Now));
        Assert.Null(order.CustomerReceivedAt);
    }

    [Fact]
    public void Customer_receipt_is_idempotent()
    {
        var order = NewOrder(OrderFulfillmentStatus.Delivered);
        Assert.True(OrderCompletionRules.MarkCustomerReceived(order, Now));
        Assert.Equal(OrderFulfillmentStatus.CustomerReceived, order.OrderFulfillmentStatus);

        Assert.False(OrderCompletionRules.MarkCustomerReceived(order, Now.AddMinutes(5)));
        Assert.Equal(Now, order.CustomerReceivedAt);

        order.OrderFulfillmentStatus = OrderFulfillmentStatus.Completed;
        Assert.False(OrderCompletionRules.MarkCustomerReceived(order, Now.AddMinutes(5)));
    }

    [Fact]
    public void Open_after_sale_keeps_the_order_open_until_resolved()
    {
        var order = NewOrder(OrderFulfillmentStatus.CustomerReceived,
            Item(1, OrderItemReceiptStatus.Confirmed),
            Item(2, OrderItemReceiptStatus.Delivered));

        Assert.False(OrderCompletionRules.TryComplete(order, new HashSet<int> { 2 }, Now));
        Assert.Equal(OrderFulfillmentStatus.CustomerReceived, order.OrderFulfillmentStatus);

        // Return đạt kiểm định, trả hết → item chốt → đơn hoàn tất
        order.OrderItems.Last().ReceiptStatus = OrderItemReceiptStatus.Returned;
        order.OrderItems.Last().ReturnedQuantity = 1;
        Assert.True(OrderCompletionRules.TryComplete(order, new HashSet<int>(), Now));
        Assert.Equal(OrderFulfillmentStatus.Completed, order.OrderFulfillmentStatus);
        Assert.Equal(Now, order.CompletedAt);
    }

    [Fact]
    public void Auto_confirmed_items_complete_a_delivered_order_and_gifts_do_not_block()
    {
        var order = NewOrder(OrderFulfillmentStatus.Delivered,
            Item(1, OrderItemReceiptStatus.AutoConfirmed),
            Item(2, OrderItemReceiptStatus.AwaitingDelivery, gift: true));

        Assert.True(OrderCompletionRules.TryComplete(order, new HashSet<int>(), Now));
    }

    [Theory]
    [InlineData(OrderFulfillmentStatus.InTransit)]
    [InlineData(OrderFulfillmentStatus.PartiallyDelivered)]
    [InlineData(OrderFulfillmentStatus.Cancelled)]
    [InlineData(OrderFulfillmentStatus.Returned)]
    public void Only_delivered_orders_can_complete(OrderFulfillmentStatus status)
    {
        var order = NewOrder(status, Item(1, OrderItemReceiptStatus.Confirmed));
        Assert.False(OrderCompletionRules.TryComplete(order, new HashSet<int>(), Now));
        Assert.Equal(status, order.OrderFulfillmentStatus);
    }

    [Theory]
    [InlineData(OrderFulfillmentStatus.Completed, 2, 0, false, true)]
    [InlineData(OrderFulfillmentStatus.Completed, 2, 1, false, true)]   // trả 1 phần vẫn được đánh giá
    [InlineData(OrderFulfillmentStatus.Completed, 2, 2, false, false)]  // trả hết
    [InlineData(OrderFulfillmentStatus.Completed, 1, 0, true, false)]   // quà tặng
    [InlineData(OrderFulfillmentStatus.CustomerReceived, 1, 0, false, false)]
    [InlineData(OrderFulfillmentStatus.Delivered, 1, 0, false, false)]
    public void Review_requires_a_completed_order(OrderFulfillmentStatus status, int qty, int returned, bool gift, bool expected)
    {
        var item = Item(1, OrderItemReceiptStatus.Confirmed, qty, returned, gift);
        Assert.Equal(expected, OrderCompletionRules.CanReview(NewOrder(status, item), item));
    }
}
