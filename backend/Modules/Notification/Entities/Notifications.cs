using System.ComponentModel.DataAnnotations.Schema;
using es;

[Table("Notifications")]
public class Notification
{
    public int NotificationId{set;get;}
    public string NotificationTitle{set;get;} = null!;
    public NotificationTypes NotificationType{set;get;} 
    public string Message{set;get;} = null!;
    public string? Data{set;get;} = null!;

    public ICollection<UserNotification> UserNotifications = new List<UserNotification>();
    
}