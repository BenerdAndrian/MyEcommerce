public interface INotificationService
{
    Task<List<NotificationResponseDto>> GetMyNotificationsAsync();
    Task<int> CountMyUnreadAsync();
    Task ReadAsync(int id);
    Task ReadAllAsync();
    Task DeleteMyNotificationByIdAsync(int id);
    Task ClearAsync();
}
