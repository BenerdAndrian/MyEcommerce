using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using es;

[Table("Notifications")]
public class Notification : Entity
{
    public string NotificationTitle{set;get;} = null!;
    public NotificationTypes NotificationType{set;get;}
    public string Message{set;get;} = null!;
    // JSON cho frontend: { entityType, entityId, link, ... }
    public string? Data{set;get;}

    public DateTime CreatedAt { get; set; }

    // Chống tạo trùng khi dispatcher gửi lại cùng sự kiện ("{eventId}:{rule}:{audience}"); unique (filtered)
    [MaxLength(200)]
    public string? DedupKey { get; set; }

    public ICollection<UserNotification> UserNotifications = new List<UserNotification>();
}
