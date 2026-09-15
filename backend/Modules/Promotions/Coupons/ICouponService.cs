public interface ICouponService
{
    Task<IEnumerable<CouponResponseDto>> GetAllCoupons();
    Task ActivateCoupon();
    Task DeActivateCoupon();

    Task<CouponResponseDto> GetCouponById(int id);

    Task<IEnumerable<OrderResponseDto>> GetCouponOrders(int id);

    Task<CouponResponseDto> CreateCoupon(
        CreateCouponDto dto);

    Task<CouponResponseDto> UpdateCoupon(
        int id,
        UpdateCouponDto dto);

    Task DeleteCoupon(int id);
    Task<List<CouponChange>> CheckoutReconcile(
    List<CouponReconcileInput> inputs);
}