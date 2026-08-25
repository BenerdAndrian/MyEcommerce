using System.ComponentModel.DataAnnotations.Schema;
using es;

[Table("UserNotifications")]
public class UserNotification
{
    public int UserNotificationId{set;get;}
    public int UserId{set;get;}
    public virtual User user{set;get;} = null!;
    public int NotificationId{set;get;}
    public virtual Notification Notification{set;get;} = null!;
    public bool IsRead{set;get;} = false;
    public DateTime SentAt{set;get;}
    public DateTime? ReadAt{set;get;}
}