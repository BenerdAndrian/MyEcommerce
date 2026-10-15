using ef;
using Microsoft.EntityFrameworkCore;

// Một thông báo gửi tới nhiều người nhận
public sealed record NotificationRequest(
    string DedupKey,
    NotificationTypes Type,
    string Title,
    string Message,
    IReadOnlyCollection<int> RecipientUserIds,
    object? Data = null);

// Bản tin đẩy realtime cho một người nhận
public sealed record NotificationPush(
    int UserId,
    int UserNotificationId,
    int NotificationId,
    NotificationTypes Type,
    string Title,
    string Message,
    string? Data,
    DateTime SentAt);

// Kênh đẩy (SignalR, email sau này...). Lỗi kênh không làm mất thông báo đã lưu.
public interface INotificationPushChannel
{
    Task PushAsync(IReadOnlyCollection<NotificationPush> pushes, CancellationToken cancellationToken);
}

public interface INotificationPublisher
{
    // Lưu (in-app) rồi đẩy qua các kênh. Idempotent theo DedupKey. Trả về số người nhận mới.
    Task<int> PublishAsync(NotificationRequest request, CancellationToken cancellationToken = default);
}

public sealed class NotificationPublisher(
    StoreDbContext db,
    IEnumerable<INotificationPushChannel> channels,
    TimeProvider timeProvider,
    ILogger<NotificationPublisher> logger) : INotificationPublisher
{
    public async Task<int> PublishAsync(NotificationRequest request, CancellationToken cancellationToken = default)
    {
        var recipients = request.RecipientUserIds.Where(x => x > 0).Distinct().ToList();
        if (recipients.Count == 0)
            return 0;

        if (await db.Notifications.AnyAsync(x => x.DedupKey == request.DedupKey, cancellationToken))
            return 0;

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var data = request.Data == null ? null : System.Text.Json.JsonSerializer.Serialize(request.Data, DomainEventTypeRegistry.JsonOptions);
        var notification = new Notification
        {
            NotificationType = request.Type,
            NotificationTitle = request.Title,
            Message = request.Message,
            Data = data,
            CreatedAt = now,
            DedupKey = request.DedupKey
        };
        var deliveries = recipients
            .Select(userId => new UserNotification { UserId = userId, Notification = notification, SentAt = now })
            .ToList();

        db.Notifications.Add(notification);
        db.UserNotifications.AddRange(deliveries);
        await db.SaveChangesAsync(cancellationToken);

        var pushes = deliveries
            .Select(x => new NotificationPush(x.UserId, x.Id, notification.Id, request.Type, request.Title, request.Message, data, now))
            .ToList();

        foreach (var channel in channels)
        {
            try
            {
                await channel.PushAsync(pushes, cancellationToken);
            }
            catch (Exception ex)
            {
                // Đã lưu in-app: người dùng vẫn thấy khi tải lại danh sách
                logger.LogWarning(ex, "Push channel {Channel} failed for notification {NotificationId}.", channel.GetType().Name, notification.Id);
            }
        }

        return recipients.Count;
    }
}
