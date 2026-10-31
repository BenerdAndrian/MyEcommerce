using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

// Client: kết nối /hubs/notifications (JWT qua header hoặc ?access_token=), lắng nghe sự kiện "notification".
// Người nhận = user id trong claim NameIdentifier (mặc định của SignalR). Nhiều instance: cần backplane (Redis) sau.
[Authorize]
public sealed class NotificationHub : Hub
{
    public const string Path = "/hubs/notifications";
    public const string ClientMethod = "notification";
    // Realtime R3: gợi ý "tải lại" trang đơn / đổi trả của chính khách { entity, id } (module Realtime gửi)
    public const string ChangedMethod = "changed";
}

public sealed class SignalRNotificationChannel(IHubContext<NotificationHub> hub) : INotificationPushChannel
{
    public async Task PushAsync(IReadOnlyCollection<NotificationPush> pushes, CancellationToken cancellationToken)
    {
        foreach (var push in pushes)
        {
            await hub.Clients.User(push.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .SendAsync(NotificationHub.ClientMethod, push, cancellationToken);
        }
    }
}
