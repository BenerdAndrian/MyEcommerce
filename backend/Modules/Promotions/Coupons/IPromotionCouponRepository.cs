using es;

public interface IPromotionCouponRepository : IBaseRepository<PromotionCoupon>
{
    // Coupon kèm Promotion + Rules/Rewards/Targets (dùng cho checkout/promotion engine)
    Task<List<PromotionCoupon>> GetByCouponIdsAsync(List<int> couponIds);

    // Mỗi user chỉ được dùng 1 coupon 1 lần
    Task<bool> HasUserUsedCouponAsync(int couponId, int userId);

    Task<bool> CodeExistsAsync(string normalizedCode, int? exceptId);

    Task<List<PromotionCoupon>> GetCouponsByPromotionId(int promotionId);

    Task<PagedResult<PromotionCoupon>> QueryCoupons(QueryCouponDto dto);
}
