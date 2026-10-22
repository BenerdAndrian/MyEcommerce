// Điểm tiêu được (s15q, user duyệt loyalty-extras A + B, 2026-10-22): luật thuần, không I/O.
// - Mỗi dòng sổ điểm dương (đơn hoàn tất, Admin cộng, trả lại điểm đã dùng) là một "lô": còn lại SpendableRemaining
//   (null = chưa bị dùng → còn nguyên Points), hết hạn ExpiresAt (null = không hết hạn; snapshot lúc cộng).
// - Số điểm tiêu được = tổng phần còn lại của các lô chưa hết hạn.
// - Tiêu điểm lấy lô sắp hết hạn trước (không hạn thì sau cùng), cùng hạn thì lô cũ trước.
// - Hạng thành viên KHÔNG dùng các luật này (chỉ dòng CountsForRank, xem LoyaltyRules): tiêu điểm không làm tụt hạng.
public static class LoyaltyWalletRules
{
    public sealed record Lot(int EntryId, int Points, int? SpendableRemaining, DateTime? ExpiresAt, DateTime OccurredAt)
    {
        public int Remaining => Math.Max(0, SpendableRemaining ?? Points);

        public bool IsUsable(DateTime now) => Remaining > 0 && (ExpiresAt is not { } at || at > now);
    }

    public sealed record Take(int EntryId, int Points, int RemainingAfter);

    public static int Balance(IEnumerable<Lot> lots, DateTime now) =>
        lots.Where(x => x.IsUsable(now)).Sum(x => x.Remaining);

    // Lấy đúng `points` điểm; thiếu → null (caller báo lỗi hoặc dùng TakeUpTo)
    public static List<Take>? TakeExactly(IEnumerable<Lot> lots, int points, DateTime now)
    {
        var takes = TakeUpTo(lots, points, now);
        return takes.Sum(x => x.Points) == points ? takes : null;
    }

    // Lấy tối đa `points` điểm (hoàn tiền sau khi khách đã tiêu điểm: trừ tới 0, không ghi nợ)
    public static List<Take> TakeUpTo(IEnumerable<Lot> lots, int points, DateTime now)
    {
        var takes = new List<Take>();
        var left = Math.Max(0, points);

        foreach (var lot in lots.Where(x => x.IsUsable(now))
                     .OrderBy(x => x.ExpiresAt ?? DateTime.MaxValue).ThenBy(x => x.OccurredAt).ThenBy(x => x.EntryId))
        {
            if (left == 0)
                break;
            var take = Math.Min(left, lot.Remaining);
            takes.Add(new Take(lot.EntryId, take, lot.Remaining - take));
            left -= take;
        }

        return takes;
    }

    // Hạn của điểm mới cộng: lifetimeMonths = 0 → không hết hạn
    public static DateTime? ExpiresAt(DateTime earnedAt, int lifetimeMonths) =>
        lifetimeMonths > 0 ? earnedAt.AddMonths(lifetimeMonths) : null;
}
