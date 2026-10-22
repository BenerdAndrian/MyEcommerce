// Sự kiện hạng thành viên (s15q, user duyệt loyalty-extras C): thông báo cho khách qua LoyaltyNotificationRule.
public enum MembershipRankChange
{
    // Lần đầu có hạng có yêu cầu điểm (> 0) hoặc lên hạng cao hơn
    Upgraded,
    // Hết kỳ, không đủ điểm giữ hạng → hạng thấp hơn
    Downgraded,
    // Hết kỳ, không còn hạng nào phù hợp
    Dropped
}

public sealed record MembershipRankChanged(
    int UserId,
    MembershipRankChange Change,
    string? OldRankName,
    string? NewRankName,
    DateTime? ValidUntil) : DomainEvent;

// Nhắc trước khi hết kỳ hạng mà với điểm hiện có khách sẽ xuống / mất hạng (NewRankName null = mất hạng)
public sealed record MembershipRankExpiring(
    int UserId,
    string RankName,
    DateTime ValidUntil,
    string? NewRankName,
    int PointsMissing) : DomainEvent;

// s15q (loyalty-extras B5): Admin điều chỉnh điểm → khách thấy số điểm + lý do
public sealed record LoyaltyPointsAdjusted(int UserId, int Points, string Reason) : DomainEvent;

// s15q (loyalty-extras C3): điểm sắp hết hạn (tổng điểm còn lại của các lô hết hạn trong N ngày tới)
public sealed record LoyaltyPointsExpiring(int UserId, int Points, DateTime ExpiresAt) : DomainEvent;
