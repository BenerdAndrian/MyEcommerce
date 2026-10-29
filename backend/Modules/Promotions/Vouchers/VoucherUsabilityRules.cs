using es;

// Luật duy nhất "user dùng được voucher này không" (s15). Trước có 2 bản: PromotionEngine (khi áp/tính lại
// ở checkout) và VoucherService (khi áp từ giỏ) — dễ lệch nhau. Nay cả hai + GET api/vouchers/me gọi chung.
// null = dùng được; ngược lại là lý do (tiếng Việt, hiển thị cho khách). Cần voucher.Promotion đã load.
public static class VoucherUsabilityRules
{
    // C2: channel = kênh đang mua (checkout online mặc định); voucher của khuyến mại không áp ở kênh này → không dùng được
    // ownUsage (hủy một dòng tại quầy): voucher đã dùng cho chính đơn đang tính lại → lượt đó không tính là hết / đã dùng
    public static string? GetUnusableReason(PromotionVoucher voucher, UserVoucher? userVoucher, DateTime now, SalesChannel channel = SalesChannel.Online,
        bool ownUsage = false)
    {
        if (!voucher.IsActive)
            return "Voucher đã bị vô hiệu hóa.";

        if (voucher.Promotion == null || !voucher.Promotion.IsActive)
            return "Chương trình khuyến mãi của voucher đã bị vô hiệu hóa.";

        if (!PromotionChannelRules.AppliesTo(voucher.Promotion.Channels, channel))
            return PromotionChannelRules.NotForChannelMessage(channel);

        if (voucher.StartedAt > now)
            return "Voucher chưa đến thời gian sử dụng.";

        if (IsExpired(voucher, now))
            return "Voucher đã hết hạn.";

        // Tính cả lượt đang giữ chỗ bởi đơn chưa chốt (ReserveQuantity)
        if (voucher.UsageLimit > 0 &&
            voucher.UsedCount + voucher.ReserveQuantity - (ownUsage ? 1 : 0) >= voucher.UsageLimit)
            return "Voucher đã hết lượt sử dụng.";

        if (userVoucher == null)
            return "Bạn không sở hữu voucher này.";

        if (userVoucher.IsUsed && !ownUsage)
            return "Bạn đã sử dụng voucher này.";

        if (userVoucher.ExpiredAt.HasValue && userVoucher.ExpiredAt.Value < now)
            return "Voucher của bạn đã hết hạn.";

        return null;
    }

    // Hết hạn theo ngày kết thúc, hoặc theo số ngày hiệu lực tính từ ngày bắt đầu
    public static bool IsExpired(PromotionVoucher voucher, DateTime now) =>
        (voucher.EndedAt.HasValue && voucher.EndedAt.Value < now) ||
        (voucher.ValidTimeDays.HasValue && voucher.StartedAt + voucher.ValidTimeDays.Value < now);
}
