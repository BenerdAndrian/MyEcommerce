using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

public sealed record OrderPlaced(int OrderId, int UserId) : DomainEvent;

public sealed record OrderStatusChanged(int OrderId, int UserId, OrderFulfillmentStatus From, OrderFulfillmentStatus To) : DomainEvent;

public sealed record OrderPaymentStatusChanged(int OrderId, int UserId, PaymentStatus From, PaymentStatus To) : DomainEvent;

// Mọi đường đổi trạng thái đơn (xác nhận, hủy, hết hạn, IPN, webhook vận chuyển, nhận hàng...) → sự kiện
public sealed class OrderChangeEventSource : IEntityChangeEventSource
{
    public IEnumerable<DomainEvent> Collect(IEnumerable<EntityEntry> modifiedEntries)
    {
        foreach (var entry in modifiedEntries)
        {
            if (entry.Entity is not es.Order order)
                continue;

            if (Changed<OrderFulfillmentStatus>(entry, nameof(es.Order.OrderFulfillmentStatus), out var fromStatus))
                yield return new OrderStatusChanged(order.Id, order.UserID, fromStatus, order.OrderFulfillmentStatus);

            if (Changed<PaymentStatus>(entry, nameof(es.Order.PaymentStatus), out var fromPayment))
                yield return new OrderPaymentStatusChanged(order.Id, order.UserID, fromPayment, order.PaymentStatus);
        }
    }

    private static bool Changed<T>(EntityEntry entry, string property, out T original) where T : struct, Enum
    {
        var prop = entry.Property(property);
        original = (T)prop.OriginalValue!;
        return prop.IsModified && !Equals(prop.OriginalValue, prop.CurrentValue);
    }
}
