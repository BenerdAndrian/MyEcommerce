using System.Linq.Expressions;
using es;

// Một chỗ cho quan hệ "khuyến mãi ↔ voucher / coupon" (thiết kế: khuyến mãi tự áp dụng thì không có mã;
// khuyến mãi "khách tự áp mã" chỉ được hưởng khi dùng voucher / coupon của nó)
public static class PromotionCodeRules
{
    // Khuyến mãi tự áp dụng cho mọi đơn đủ điều kiện → voucher / coupon của nó vô nghĩa (ai cũng được hưởng)
    public static void EnsureAcceptsCodes(Promotion promotion)
    {
        if (!promotion.IsUserAppliedPromotion)
            throw new BadRequestException(
                "Khuyến mãi này đang tự áp dụng cho mọi đơn đủ điều kiện nên không tạo voucher / coupon được. " +
                "Muốn khách phải dùng mã, hãy tạo khuyến mãi mới ở chế độ \"khách tự áp mã\".");
    }

    // Khuyến mãi cần mã mà không còn voucher / coupon nào dùng được → không ai được hưởng (màn quản trị cảnh báo)
    public static bool NeedsActiveCode(bool isUserApplied, bool hasUsableCode) => isUserApplied && !hasUsableCode;

    // Voucher / coupon còn dùng được: đang bật và chưa hết hạn (dạng biểu thức để lọc ngay trong truy vấn)
    public static Expression<Func<PromotionVoucher, bool>> UsableVoucher(DateTime now) =>
        v => v.IsActive && (v.EndedAt == null || v.EndedAt >= now);

    public static Expression<Func<PromotionCoupon, bool>> UsableCoupon(DateTime now) =>
        c => c.IsActive && (c.EndedAt == null || c.EndedAt >= now);

    public static bool HasUsableCode(Promotion promotion, DateTime now) =>
        promotion.PromotionVouchers.Any(UsableVoucher(now).Compile()) || promotion.PromotionCoupons.Any(UsableCoupon(now).Compile());
}
