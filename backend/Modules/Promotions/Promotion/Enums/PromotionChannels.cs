// C2 (POS, user duyệt 2026-10-27): khuyến mại áp ở kênh nào. Mặc định cả hai (khuyến mại cũ giữ nguyên hành vi).
[Flags]
public enum PromotionChannels
{
    Online = 1,
    Store = 2,
    All = Online | Store
}

// Một chỗ quyết định khuyến mại / voucher / coupon có dùng được ở kênh bán này không
public static class PromotionChannelRules
{
    public static PromotionChannels Flag(SalesChannel channel) =>
        channel == SalesChannel.Store ? PromotionChannels.Store : PromotionChannels.Online;

    public static bool AppliesTo(PromotionChannels channels, SalesChannel channel) => (channels & Flag(channel)) != 0;

    // Admin bỏ trống = cả hai kênh; phải chọn ít nhất một kênh hợp lệ
    public static PromotionChannels Normalize(PromotionChannels? channels)
    {
        var value = channels ?? PromotionChannels.All;
        if (value == 0 || (value & ~PromotionChannels.All) != 0)
            throw new BadRequestException("Kênh áp dụng khuyến mại không hợp lệ (1 Online, 2 Cửa hàng, 3 Cả hai).");
        return value;
    }

    public static string NotForChannelMessage(SalesChannel channel) =>
        channel == SalesChannel.Store ? "Mã này chỉ dùng khi mua online." : "Mã này chỉ dùng khi mua tại cửa hàng.";
}

// C4: kênh bán của lần tính khuyến mại hiện tại (scoped theo request). Checkout online giữ mặc định Online; quầy POS đặt
// Store trước khi gọi PromotionEngine → lọc khuyến mại tự động, voucher, coupon theo kênh ở đúng các điểm của C2.
public sealed class PromotionChannelContext
{
    public SalesChannel Channel { get; set; } = SalesChannel.Online;

    // s15v hủy một dòng tại quầy (design/pos-line-cancel.md LC4): tính lại khuyến mại của một đơn ĐÃ có → lượt dùng của chính đơn đó
    // (khuyến mại tự động / voucher / coupon đang giữ chỗ hoặc đã chốt) không bị tính là "hết lượt / đã dùng". Rỗng = tính như đơn mới.
    public PromotionOwnUsage OwnUsage { get; set; } = PromotionOwnUsage.None;
}

public sealed record PromotionOwnUsage(IReadOnlySet<int> PromotionIds, IReadOnlySet<int> VoucherIds, IReadOnlySet<int> CouponIds)
{
    public static readonly PromotionOwnUsage None = new(new HashSet<int>(), new HashSet<int>(), new HashSet<int>());
}

