public interface IUserNotificationRepository : IBaseRepository<UserNotification>
{
    Task<List<UserNotification>>GetByUserId(int userId);
    Task<int> CountUnreadAsync(int userId);
    Task<UserNotification?>GetByNotificationAndUserIdAsync(int notificationId,int userId);
    Task DeleteAllUserNotificationsByUserId(int userId);
    Task MarkAllUserNotificationAsReadAsync(int userId);
    Task AddManyUserNotifications(List<UserNotification>userNotifications);
}