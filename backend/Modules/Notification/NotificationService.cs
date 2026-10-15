public class NotificationService : INotificationService
{
    private readonly INotificationRepository _notificationRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IUserNotificationRepository _userNotificationRepository;
    private readonly ICurrentUserService _currentUserService;

    public NotificationService(IUnitOfWork unitOfWork, ICurrentUserService currentUserService, INotificationRepository notificationRepository, IUserNotificationRepository userNotificationRepository)
    {
        _notificationRepository = notificationRepository;
        _unitOfWork = unitOfWork;
        _currentUserService = currentUserService;
        _userNotificationRepository = userNotificationRepository;
    }

    public async Task<List<NotificationResponseDto>> GetMyNotificationsAsync()
    {
        var userId = _currentUserService.UserId;
        var myNotifications = await _userNotificationRepository.GetByUserId(userId);
        return myNotifications.Select(x => new NotificationResponseDto
        {
            UserNotificationId = x.Id,
            IsRead = x.IsRead,
            NotificationId = x.Notification.Id,
            NotificationTitle = x.Notification.NotificationTitle,
            Notificationtype = x.Notification.NotificationType,
            Message = x.Notification.Message,
            ReadAt = x.ReadAt,
            SentAt = x.SentAt,
            data = x.Notification.Data ?? "",
        }).ToList();
    }

    public Task<int> CountMyUnreadAsync() =>
        _userNotificationRepository.CountUnreadAsync(_currentUserService.UserId);

    public async Task ReadAsync(int id)
    {
        var userId = _currentUserService.UserId;
        var userNotification = await _userNotificationRepository.GetByNotificationAndUserIdAsync(id, userId);
        if (userNotification == null) throw new NotFoundException("thông báo này ko tồn tại.");
        if (userNotification.IsRead) throw new BadRequestException("Thông báo này đã được đọc rồi.");
        userNotification.IsRead = true;
        userNotification.ReadAt = DateTime.UtcNow;
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task ReadAllAsync()
    {
        var userId = _currentUserService.UserId;
        var userNotifications = await _userNotificationRepository.GetByUserId(userId);
        await _userNotificationRepository.MarkAllUserNotificationAsReadAsync(userId);
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task DeleteMyNotificationByIdAsync(int userNotificationId)
    {
        var userNotification = await _userNotificationRepository.GetByIdAsync(userNotificationId);
        if (userNotification == null) throw new NotFoundException("Không tìm thấy thông báo này.");
        var userId = _currentUserService.UserId;
        if (userNotification.UserId != userId) throw new NotFoundException("Thông báo này chưa từng được gửi cho bạn.");
        await _userNotificationRepository.DeleteByIdAsync(userNotificationId);
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task ClearAsync()
    {
        var userId = _currentUserService.UserId;
        await _userNotificationRepository.DeleteAllUserNotificationsByUserId(userId);
        await _unitOfWork.SaveChangesAsync();
    }

    //Internal service
    //tạo và gửi thông báo tới 1 user cụ thể
    public async Task CreateAsync(
    int userId,
    NotificationTypes type,
    string title,
    string message,
    string? data = null
    )
    {
        var notification = new Notification
        {
            NotificationType = type,
            NotificationTitle = title,
            Message = message,
            Data = data,
        };

        await _notificationRepository.AddAsync(notification);

        var userNotification = new UserNotification
        {
            UserId = userId,
            Notification = notification,
            IsRead = false,
            SentAt = DateTime.UtcNow,
        };
        await _userNotificationRepository.AddAsync(userNotification);
        await _unitOfWork.SaveChangesAsync();
    }

    //tạo và gửi thông báo cho nhiều user(cùng 1 thông báo)
    public async Task CreateNotificationForManyUsers(
    List<int> userIds,
    NotificationTypes type,
    string title,
    string message,
    string? data = null
    )
    {
        if (userIds == null || userIds.Count == 0) throw new BadRequestException("Danh sách user nhận thông báo không được rỗng.");
        var uniqueUserIds = userIds.Distinct().ToList();
        var notification = new Notification
        {
            NotificationType = type,
            NotificationTitle = title,
            Message = message,
            Data = data,
        };

        await _notificationRepository.AddAsync(notification);

        var userNotifications = uniqueUserIds.Select(x => new UserNotification
        {
            UserId = x,
            Notification = notification,
            IsRead = false,
            SentAt = DateTime.UtcNow,
        }).ToList();

        await _userNotificationRepository.AddManyUserNotifications(userNotifications);
        await _unitOfWork.SaveChangesAsync();
    }
}