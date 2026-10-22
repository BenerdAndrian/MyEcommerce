// s15q (user duyệt loyalty-extras C1–C2): khách biết khi lên / xuống / mất hạng thành viên và được nhắc trước khi hết kỳ
// nếu sẽ xuống hạng. Kênh: in-app + realtime (email khi shop có domain).
public sealed class LoyaltyNotificationRule(INotificationPublisher publisher)
    : IDomainEventHandler<MembershipRankChanged>,
      IDomainEventHandler<MembershipRankExpiring>,
      IDomainEventHandler<LoyaltyPointsAdjusted>,
      IDomainEventHandler<LoyaltyPointsExpiring>
{
    private const string Rule = nameof(LoyaltyNotificationRule);

    private static readonly object Data = new { entityType = "membership", link = "/account/membership" };

    private static string Date(DateTime value) => value.ToString("dd/MM/yyyy");

    public Task HandleAsync(MembershipRankChanged e, CancellationToken cancellationToken)
    {
        var (type, title, body) = e.Change switch
        {
            MembershipRankChange.Upgraded => (NotificationTypes.MembershipRankUpgraded, "Chúc mừng bạn lên hạng",
                $"Bạn đã đạt hạng {e.NewRankName}" + (e.ValidUntil is { } until ? $" (hiệu lực tới {Date(until)})." : ".")),
            MembershipRankChange.Downgraded => (NotificationTypes.MembershipRankDowngraded, "Hạng thành viên đã thay đổi",
                $"Kỳ hạng {e.OldRankName} đã kết thúc, hạng hiện tại của bạn là {e.NewRankName}."),
            _ => (NotificationTypes.MembershipRankDowngraded, "Hạng thành viên đã hết hạn",
                $"Kỳ hạng {e.OldRankName} đã kết thúc và bạn chưa đủ điểm cho hạng nào. Mua sắm để tích điểm lên hạng lại.")
        };

        return publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, Rule, "customer"), type, title, body, [e.UserId], Data), cancellationToken);
    }

    public Task HandleAsync(MembershipRankExpiring e, CancellationToken cancellationToken) =>
        publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, Rule, "customer"), NotificationTypes.MembershipRankExpiring, "Hạng thành viên sắp hết kỳ",
            $"Hạng {e.RankName} hết kỳ ngày {Date(e.ValidUntil)}. Tích thêm {e.PointsMissing} điểm để giữ hạng" +
            (e.NewRankName == null ? ", nếu không bạn sẽ mất hạng." : $", nếu không bạn sẽ xuống hạng {e.NewRankName}."),
            [e.UserId], Data), cancellationToken);

    public Task HandleAsync(LoyaltyPointsAdjusted e, CancellationToken cancellationToken) =>
        publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, Rule, "customer"), NotificationTypes.LoyaltyPointsAdjusted,
            e.Points > 0 ? "Bạn được cộng điểm thưởng" : "Điểm thưởng đã được điều chỉnh",
            (e.Points > 0 ? $"+{e.Points}" : $"{e.Points}") + $" điểm. Lý do: {e.Reason}",
            [e.UserId], Data), cancellationToken);

    public Task HandleAsync(LoyaltyPointsExpiring e, CancellationToken cancellationToken) =>
        publisher.PublishAsync(new NotificationRequest(
            OrderNotification.Key(e, Rule, "customer"), NotificationTypes.LoyaltyPointsExpiring, "Điểm thưởng sắp hết hạn",
            $"{e.Points} điểm của bạn sẽ hết hạn từ ngày {Date(e.ExpiresAt)}. Dùng điểm để giảm giá cho đơn hàng tiếp theo.",
            [e.UserId], Data), cancellationToken);
}
