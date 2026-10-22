// Dùng điểm giảm giá khi checkout (s15q, user duyệt loyalty-extras A + 2026-10-23): luật thuần, không I/O.
// Mọi giá trị là cài đặt Admin (BusinessSettings, snapshot vào phiên checkout và đơn):
//   bật/tắt, 1 điểm = PointValue (VND), tối đa MaxPercent % tiền hàng, tối thiểu MinPoints điểm mỗi lần.
// Thứ tự áp dụng CỐ ĐỊNH (user 2026-10-23): sau mọi khuyến mại và voucher/coupon → căn cứ là tiền hàng sau giảm giá.
// Điểm chỉ trừ vào tiền hàng, không trừ phí ship.
public static class LoyaltyRedeemRules
{
    public sealed record Terms(int PointValue, int MaxPercent, int MinPoints);

    // Số điểm tối đa dùng được cho đơn (chưa xét số dư của khách)
    public static int MaxPointsForOrder(decimal productAmountAfterDiscounts, Terms terms)
    {
        if (productAmountAfterDiscounts <= 0 || terms.PointValue <= 0)
            return 0;
        var cap = Math.Floor(productAmountAfterDiscounts * terms.MaxPercent / 100m);
        return (int)Math.Min(int.MaxValue, Math.Floor(cap / terms.PointValue));
    }

    public static decimal Discount(int points, Terms terms) => Math.Max(0, points) * (decimal)terms.PointValue;

    // Lỗi tiếng Việt khi khách chọn số điểm không hợp lệ; null = hợp lệ. points = 0 luôn hợp lệ (bỏ dùng điểm).
    public static string? Validate(int points, int spendable, decimal productAmountAfterDiscounts, Terms terms)
    {
        if (points == 0)
            return null;
        if (points < 0)
            return "Số điểm không hợp lệ.";
        if (points < terms.MinPoints)
            return $"Cần dùng tối thiểu {terms.MinPoints} điểm mỗi lần.";
        if (points > spendable)
            return $"Bạn chỉ còn {spendable} điểm dùng được.";
        var max = MaxPointsForOrder(productAmountAfterDiscounts, terms);
        if (points > max)
            return $"Đơn này dùng tối đa {max} điểm ({terms.MaxPercent}% tiền hàng sau khuyến mại).";
        return null;
    }

    // Tính lại phiên (đổi voucher, xóa hàng...): giữ số điểm nếu còn trong giới hạn, không thì hạ về mức tối đa;
    // dưới mức tối thiểu thì bỏ dùng điểm.
    public static int Clamp(int points, decimal productAmountAfterDiscounts, Terms terms)
    {
        if (points <= 0)
            return 0;
        var allowed = Math.Min(points, MaxPointsForOrder(productAmountAfterDiscounts, terms));
        return allowed >= terms.MinPoints ? allowed : 0;
    }
}
