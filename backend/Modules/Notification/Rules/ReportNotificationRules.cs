// Thông báo cho report: Admin biết có report mới; người báo cáo biết kết quả; tác giả biết bình luận bị ẩn.
internal static class ReportNotification
{
    public static object Data(int reportId, ReportTargetType type, int targetId) =>
        new { entityType = "report", entityId = reportId, targetType = type.ToString(), targetId };

    public static string TargetText(ReportTargetType type) => type switch
    {
        ReportTargetType.Comment => "bình luận",
        ReportTargetType.Product => "sản phẩm",
        ReportTargetType.ChatMessage => "tin nhắn hỗ trợ",
        _ => "đối tượng"
    };
}

public sealed class ReportFiledNotificationRule(INotificationPublisher publisher, INotificationRecipients recipients)
    : IDomainEventHandler<ReportFiled>
{
    public async Task HandleAsync(ReportFiled e, CancellationToken cancellationToken)
    {
        // Chỉ báo khi đối tượng có report mới (người báo cáo thêm vào report đang chờ: không báo lại)
        if (!e.IsNewReport)
            return;

        await publisher.PublishAsync(new NotificationRequest(
            $"{e.EventId}:{nameof(ReportFiledNotificationRule)}:admin",
            NotificationTypes.ReportCreated,
            "Báo cáo mới cần xử lý",
            $"Có báo cáo mới về {ReportNotification.TargetText(e.TargetType)} #{e.TargetId}.",
            await recipients.AdminsAsync(cancellationToken),
            ReportNotification.Data(e.ReportId, e.TargetType, e.TargetId)), cancellationToken);
    }
}

public sealed class ReportResolvedNotificationRule(
    INotificationPublisher publisher,
    IUserReportRepository userReports) : IDomainEventHandler<ReportResolved>
{
    public async Task HandleAsync(ReportResolved e, CancellationToken cancellationToken)
    {
        var target = ReportNotification.TargetText(e.TargetType);
        var data = ReportNotification.Data(e.ReportId, e.TargetType, e.TargetId);

        await publisher.PublishAsync(new NotificationRequest(
            $"{e.EventId}:{nameof(ReportResolvedNotificationRule)}:reporters",
            NotificationTypes.ReportResolved,
            e.Accepted ? "Báo cáo đã được chấp nhận" : "Báo cáo đã bị từ chối",
            e.Accepted
                ? $"Cảm ơn bạn! Báo cáo về {target} #{e.TargetId} đã được xử lý."
                : $"Báo cáo về {target} #{e.TargetId} không vi phạm quy định.",
            await userReports.GetReporterIdsAsync(e.ReportId),
            data), cancellationToken);

        if (e.Accepted && e.TargetType == ReportTargetType.Comment && e.AffectedUserId is { } author)
        {
            await publisher.PublishAsync(new NotificationRequest(
                $"{e.EventId}:{nameof(ReportResolvedNotificationRule)}:author",
                NotificationTypes.CommentHidden,
                "Bình luận của bạn đã bị ẩn",
                $"Bình luận #{e.TargetId} đã bị ẩn do vi phạm quy định.",
                [author],
                data), cancellationToken);
        }
    }
}
