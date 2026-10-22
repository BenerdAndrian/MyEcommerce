// Tích điểm hạng thành viên (user duyệt 2026-10-21): luật thuần, không I/O.
// - Điểm = floor(tiền hàng khách đã trả, không gồm phí ship, trừ phần hàng đã hoàn / số tiền cho 1 điểm).
// - Hạng = hạng đang bật cao nhất có RequiredPoints ≤ điểm tích trong ExpirationDays ngày gần nhất của chính hạng đó
//   (null = không giới hạn thời gian).
// - Lên hạng ngay; giữ nguyên tới hết hạn rồi mới xuống / gia hạn.
public static class LoyaltyRules
{
    public sealed record RankInfo(int RankId, int RequiredPoints, int? ExpirationDays);

    public sealed record Entry(int Points, DateTime OccurredAt);

    public sealed record Resolution(RankInfo? Rank, int Points);

    public enum Change
    {
        None,
        Assign,
        Upgrade,
        Keep,
        Renew,
        Downgrade,
        Drop
    }

    public static int PointsFor(decimal netProductAmount, int moneyPerPoint)
    {
        if (moneyPerPoint <= 0)
            throw new ArgumentOutOfRangeException(nameof(moneyPerPoint));
        return netProductAmount <= 0 ? 0 : (int)Math.Floor(netProductAmount / moneyPerPoint);
    }

    public static int PointsInWindow(IEnumerable<Entry> entries, int? windowDays, DateTime now) =>
        Math.Max(0, entries
            .Where(x => windowDays is not { } days || x.OccurredAt > now.AddDays(-days))
            .Sum(x => x.Points));

    public static Resolution Resolve(IEnumerable<RankInfo> activeRanks, IReadOnlyCollection<Entry> entries, DateTime now)
    {
        foreach (var rank in activeRanks.OrderByDescending(x => x.RequiredPoints).ThenBy(x => x.RankId))
        {
            var points = PointsInWindow(entries, rank.ExpirationDays, now);
            if (points >= rank.RequiredPoints)
                return new Resolution(rank, points);
        }

        return new Resolution(null, PointsInWindow(entries, null, now));
    }

    // current: hạng hiện tại (null = chưa có); currentUsable = hạng đó còn bật; validUntil = hết kỳ của hạng hiện tại
    public static Change Decide(RankInfo? current, bool currentUsable, DateTime? validUntil, RankInfo? resolved, DateTime now)
    {
        var periodEnded = !currentUsable || (validUntil is { } until && until <= now);

        if (current == null)
            return resolved == null ? Change.None : Change.Assign;
        if (resolved == null)
            return periodEnded ? Change.Drop : Change.Keep;
        if (resolved.RankId == current.RankId)
            return periodEnded ? Change.Renew : Change.Keep;
        if (resolved.RequiredPoints > current.RequiredPoints)
            return Change.Upgrade;
        return periodEnded ? Change.Downgrade : Change.Keep;
    }

    // Nhắc trước hết kỳ (s15q): nếu không tích thêm điểm, tới validUntil khách sẽ ra sao. Trả hạng mới (null = mất hạng)
    // và số điểm còn thiếu để giữ hạng hiện tại; null = vẫn giữ được (không cần nhắc).
    public sealed record ExpiryOutlook(RankInfo? NewRank, int PointsMissing);

    public static ExpiryOutlook? OutlookAtPeriodEnd(RankInfo current, IEnumerable<RankInfo> activeRanks,
        IReadOnlyCollection<Entry> entries, DateTime validUntil)
    {
        var atEnd = Resolve(activeRanks, entries, validUntil);
        var change = Decide(current, true, validUntil, atEnd.Rank, validUntil);
        if (change is not (Change.Downgrade or Change.Drop))
            return null;

        var missing = current.RequiredPoints - PointsInWindow(entries, current.ExpirationDays, validUntil);
        return new ExpiryOutlook(atEnd.Rank, Math.Max(1, missing));
    }

    public static DateTime? ValidUntil(RankInfo rank, DateTime from) =>
        rank.ExpirationDays is { } days ? from.AddDays(days) : null;
}
