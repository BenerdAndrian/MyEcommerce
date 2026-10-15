public class NotificationResponseDto
{
    // Id dùng cho DELETE api/Notification/myNotification/{userNotificationId}
    public int UserNotificationId{set;get;}
    public int NotificationId{set;get;}
    public bool IsRead{set;get;}
    public string NotificationTitle{set;get;} = null!;
    public NotificationTypes Notificationtype{set;get;}
    public string data{set;get;} = null!;
    public string Message{set;get;} = null!;
    public DateTime SentAt{set;get;}
    public DateTime? ReadAt{set;get;}

}