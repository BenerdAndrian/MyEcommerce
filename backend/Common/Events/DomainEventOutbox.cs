using ef;

// Ghi sự kiện tường minh (vd. "đơn được tạo", "report được tạo"): thêm vào DbContext hiện tại, được lưu cùng lần
// SaveChanges kế tiếp của service (cùng transaction). Không tự SaveChanges.
public interface IDomainEventOutbox
{
    void Add(DomainEvent domainEvent);
}

public sealed class DomainEventOutbox(StoreDbContext db) : IDomainEventOutbox
{
    public void Add(DomainEvent domainEvent) => db.Set<DomainEventOutboxMessage>().Add(ToMessage(domainEvent));

    internal static DomainEventOutboxMessage ToMessage(DomainEvent domainEvent) => new()
    {
        EventId = domainEvent.EventId,
        Type = DomainEventTypeRegistry.NameOf(domainEvent),
        Payload = DomainEventTypeRegistry.Serialize(domainEvent),
        OccurredAt = domainEvent.OccurredAt,
        Status = DomainEventOutboxStatus.Pending
    };
}
