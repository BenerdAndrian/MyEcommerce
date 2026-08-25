using ef;
using Microsoft.EntityFrameworkCore;

public class UserNotificationRepository : BaseRepository<UserNotification>, IUserNotificationRepository
{
    public UserNotificationRepository(StoreDbContext _context) : base(_context) { }
    public async Task<List<UserNotification>> GetByUserId(int userId)
    {
      return await _dbSet.Where(x=>x.UserId == userId).ToListAsync();
    }

    public async Task MarkAllUserNotificationAsReadAsync(int userId)
    {
        await _dbSet.Where(x=>x.UserId == userId && !x.IsRead)
        .ExecuteUpdateAsync(setters=>setters.SetProperty(x=>x.IsRead, true)
                                            .SetProperty(x=>x.ReadAt,DateTime.UtcNow));
    }

    public async Task<UserNotification?> GetByNotificationAndUserIdAsync(int notificationId, int userId)
    {
        return await _dbSet.FirstOrDefaultAsync(x=>x.UserId == userId && x.NotificationId == notificationId); 
    }

    public async Task DeleteAllUserNotificationsByUserId(int userId)
    {
        await _dbSet.Where(x=>x.UserId == userId).ExecuteDeleteAsync();
    }
    
    public async Task AddManyUserNotifications(List<UserNotification> userNotifications)
    {
        await _dbSet.AddRangeAsync(userNotifications);
    }
}