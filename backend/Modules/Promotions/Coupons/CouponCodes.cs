using es;
using Microsoft.EntityFrameworkCore;

// Mã coupon (s15c): khách GÕ MÃ (trước đây API chỉ nhận couponId nên frontend phải biết id). Một nơi chuẩn hóa mã
// (trim + chữ hoa, cùng cách lưu khi tạo/sửa) và đổi mã → coupon; mã là duy nhất (kiểm ở service + unique index).
public static class CouponCodes
{
    public const int MaxLength = 50;

    public static string Normalize(string code) => code.Trim().ToUpperInvariant();
}

public interface ICouponCodeResolver
{
    // CouponCode có mà CouponId chưa có → điền CouponId (mã không tồn tại → 404). Trả lại chính implementation.
    Task<PromotionImplementation> ResolveAsync(PromotionImplementation implementation);
}

public class CouponCodeResolver(ef.StoreDbContext db) : ICouponCodeResolver
{
    public async Task<PromotionImplementation> ResolveAsync(PromotionImplementation implementation)
    {
        if (implementation.CouponId.HasValue || string.IsNullOrWhiteSpace(implementation.CouponCode))
            return implementation;

        var code = CouponCodes.Normalize(implementation.CouponCode);
        implementation.CouponId = await db.Set<PromotionCoupon>().AsNoTracking()
            .Where(x => x.Code == code)
            .Select(x => (int?)x.Id)
            .FirstOrDefaultAsync()
            ?? throw new NotFoundException("Mã giảm giá không tồn tại.");
        implementation.CouponCode = null;
        return implementation;
    }
}
