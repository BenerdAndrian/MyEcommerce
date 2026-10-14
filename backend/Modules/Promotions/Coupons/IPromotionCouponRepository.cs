using es;

public interface IPromotionCouponRepository : IBaseRepository<PromotionCoupon>
{
    // Coupon kèm Promotion + Rules/Rewards/Targets (dùng cho checkout/promotion engine)
    Task<List<PromotionCoupon>> GetByCouponIdsAsync(List<int> couponIds);

    Task<List<PromotionCoupon>> GetForCheckoutReconcileAsync(List<int> couponIds);

    // Mỗi user chỉ được dùng 1 coupon 1 lần
    Task<bool> HasUserUsedCouponAsync(int couponId, int userId);

    Task<List<PromotionCoupon>> GetCouponsByPromotionId(int promotionId);

    Task<List<PromotionCoupon>> QueryCoupons(QueryCouponDto dto);
}
