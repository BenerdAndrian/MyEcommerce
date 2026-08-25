using ef;

public class NotificationRepository : BaseRepository<Notification>, INotificationRepository
{
    public NotificationRepository(StoreDbContext _context) : base(_context){}
}