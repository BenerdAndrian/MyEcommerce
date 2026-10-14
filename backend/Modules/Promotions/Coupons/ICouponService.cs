public interface ICouponService
{
    Task<IEnumerable<CouponResponseDto>> GetAllCoupons(
        QueryCouponDto dto);

    Task ActivateCoupon(int id);
    Task DeActivateCoupon(int id);

    Task<CouponResponseDetailDto> GetCouponById(int id);

    Task<IEnumerable<OrderResponseDto>> GetCouponOrders(int id);

    Task<CouponResponseDto> CreateCoupon(CreateCouponDto dto);

    Task<CouponResponseDto> UpdateCoupon(
        int id,
        UpdateCouponDto dto);

    Task DeleteCoupon(int id);

    // Order đặt trước khi có PromotionUsageReservation bị hủy: trả lượt dùng (UsedCount--),
    // không SaveChanges. Order mới dùng IPromotionUsageService.
    Task ReleaseCouponsAsync(List<int> couponIds);
    Task<List<CouponChange>> CheckoutReconcile(
        List<CouponReconcileInput> inputs);

    Task<UserAppliedPromotionCache> ValidateCouponApplicationAsync(
        int couponId,
        CheckoutSession session);

    Task<UserAppliedPromotionCache> ValidateCouponRemoveAsync(
        int couponId,
        CheckoutSession session);

    Task<List<UserAppliedPromotionCache>>
    RecalculateCheckoutCouponsAsync(
        List<int> couponIds,
        CheckoutSession session);
}