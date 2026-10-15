public interface INotificationService
{
    Task<List<NotificationResponseDto>> GetMyNotificationsAsync();
    Task<int> CountMyUnreadAsync();
    Task ReadAsync(int id);
    Task ReadAllAsync();
    Task DeleteMyNotificationByIdAsync(int id);
    Task ClearAsync();

    //internal 
    Task CreateNotificationForManyUsers(
    List<int> userIds,
    NotificationTypes type,
    string title,
    string message,
    string? data = null
    );

    Task CreateAsync(
       int userId,
       NotificationTypes type,
       string title,
       string message,
       string? data = null
    );
}