using backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Tests.Notifications;

// s15i: hộp thư thông báo của user (api/Notification): đếm chưa đọc, đọc 1 / đọc hết, xóa 1 / xóa hết; chỉ trên
// thông báo của chính mình (của người khác = 404). Thông báo dựng thẳng trong DB (luồng tạo thật: NotificationWorkflowTests).
public class NotificationInboxTests
{
    private const int Me = 3;
    private const int Other = 2;

    private static INotificationService Inbox(IServiceProvider sp) => sp.GetRequiredService<INotificationService>();

    private static async Task<(int NotificationId, int UserNotificationId)> SendAsync(AppHarness app, int userId, string title)
    {
        await using var db = app.CreateDbContext();
        var notification = new Notification { NotificationType = default, NotificationTitle = title, Message = title + " message" };
        var userNotification = new UserNotification { UserId = userId, Notification = notification, SentAt = DateTime.UtcNow };
        db.Add(userNotification);
        await db.SaveChangesAsync();
        return (notification.Id, userNotification.Id);
    }

    [Fact]
    public async Task User_reads_and_deletes_only_their_own_notifications()
    {
        await using var app = new AppHarness();
        var a = await SendAsync(app, Me, "A");
        var b = await SendAsync(app, Me, "B");
        var c = await SendAsync(app, Me, "C");
        var others = await SendAsync(app, Other, "X");

        app.ActAs(Me, "Customer");
        Assert.Equal(3, await app.RunAsync(sp => Inbox(sp).CountMyUnreadAsync()));

        await app.RunAsync(sp => Inbox(sp).ReadAsync(a.NotificationId));
        await Assert.ThrowsAsync<BadRequestException>(() => app.RunAsync(sp => Inbox(sp).ReadAsync(a.NotificationId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Inbox(sp).ReadAsync(others.NotificationId)));
        Assert.Equal(2, await app.RunAsync(sp => Inbox(sp).CountMyUnreadAsync()));
        Assert.NotNull((await app.RunAsync(sp => Inbox(sp).GetMyNotificationsAsync())).Single(x => x.NotificationId == a.NotificationId).ReadAt);

        await app.RunAsync(sp => Inbox(sp).ReadAllAsync());
        Assert.Equal(0, await app.RunAsync(sp => Inbox(sp).CountMyUnreadAsync()));

        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Inbox(sp).DeleteMyNotificationByIdAsync(others.UserNotificationId)));
        await Assert.ThrowsAsync<NotFoundException>(() => app.RunAsync(sp => Inbox(sp).DeleteMyNotificationByIdAsync(999_999)));
        await app.RunAsync(sp => Inbox(sp).DeleteMyNotificationByIdAsync(b.UserNotificationId));
        Assert.Equal([a.UserNotificationId, c.UserNotificationId],
            (await app.RunAsync(sp => Inbox(sp).GetMyNotificationsAsync())).Select(x => x.UserNotificationId).OrderBy(x => x));

        await app.RunAsync(sp => Inbox(sp).ClearAsync());
        Assert.Empty(await app.RunAsync(sp => Inbox(sp).GetMyNotificationsAsync()));

        // Người khác không bị ảnh hưởng (đọc hết / xóa hết chỉ trên hộp thư của mình)
        await using var db = app.CreateDbContext();
        var theirs = await db.UserNotifications.AsNoTracking().SingleAsync(x => x.UserId == Other);
        Assert.False(theirs.IsRead);
    }
}
