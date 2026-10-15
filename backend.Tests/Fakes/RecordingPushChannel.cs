using System.Collections.Concurrent;

// Ghi lại thông báo đã đẩy realtime để test kiểm tra (người nhận, loại, nội dung)
public sealed class RecordingPushChannel : INotificationPushChannel
{
    public ConcurrentQueue<NotificationPush> Pushed { get; } = new();

    public Task PushAsync(IReadOnlyCollection<NotificationPush> pushes, CancellationToken cancellationToken)
    {
        foreach (var push in pushes)
            Pushed.Enqueue(push);
        return Task.CompletedTask;
    }
}
