public class NotificationResponseDto
{
    public int NotificationId{set;get;}
    public string NotificationTitle{set;get;} = null!;
    public NotificationTypes Notificationtype{set;get;}
    public string data{set;get;} = null!;
    public string Message{set;get;} = null!;
    public DateTime SentAt{set;get;}
    public DateTime? ReadAt{set;get;}

}