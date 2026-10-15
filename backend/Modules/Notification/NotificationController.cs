using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
public class NotificationController : ControllerBase
{
    private readonly INotificationService _notificationService;
    public NotificationController(INotificationService notificationService)
    {
        _notificationService = notificationService;
    }

    //Get api/notifications/me
    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> GetMyNotifications()
    {
        var myNotifications = await _notificationService.GetMyNotificationsAsync();
        return Ok(myNotifications);
    }

    // GET api/Notification/me/unread-count: số thông báo chưa đọc (badge); realtime qua /hubs/notifications
    [Authorize]
    [HttpGet("me/unread-count")]
    public async Task<IActionResult> GetMyUnreadCount()
    {
        return Ok(new { unread = await _notificationService.CountMyUnreadAsync() });
    }

    //Patch api/notification/{notificationId}/Read
    [Authorize]
    [HttpPatch("{notificationId}/Read")]
    public async Task<IActionResult> ReadNotification(int notificationId)
    {
        await _notificationService.ReadAsync(notificationId);
        return Ok();
    }
    //Patch api/notification/{notificationId}/ReadAll
    [Authorize]
    [HttpPatch("ReadAll")]
    public async Task<IActionResult> ReadAllNotification()
    {
        await _notificationService.ReadAllAsync();
        return Ok();
    }
    //delete api/notification/{notificationId}
    [Authorize]
    [HttpDelete("myNotification/{UserNotificationId}")]
    public async Task<IActionResult> DeleteMyNotification(int UserNotificationId)
    {
        await _notificationService.DeleteMyNotificationByIdAsync(UserNotificationId);
        return NoContent();
    }
    //delete api/notification/me : clear thong bao
    [Authorize]
    [HttpDelete("clear")]
    public async Task<IActionResult> ClearNotifications()
    {
        await _notificationService.ClearAsync();
        return Ok();
    }
}