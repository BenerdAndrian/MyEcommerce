// Sự kiện nghiệp vụ đã xảy ra (quá khứ). Được ghi vào outbox trong CÙNG transaction với thay đổi nghiệp vụ
// rồi DomainEventDispatcher gửi tới các IDomainEventHandler<T> (thông báo, tích hợp...). Thêm phản ứng mới cho một
// sự kiện = thêm 1 class handler (tự đăng ký), không sửa service phát sự kiện.
public abstract record DomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();

    public DateTime OccurredAt { get; init; } = DateTime.UtcNow;
}

// Handler phải idempotent: dispatcher có thể gọi lại khi lần trước lỗi (at-least-once)
public interface IDomainEventHandler<in TEvent> where TEvent : DomainEvent
{
    Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken);
}
