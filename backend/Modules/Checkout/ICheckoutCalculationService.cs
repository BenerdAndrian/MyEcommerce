public interface ICheckoutCalculationService
{
    Task<CheckoutSession> ApplyVoucherToCheckoutAsync(
        int checkoutSessionId,
        int voucherId);

    Task<CheckoutSession> RemoveVoucherFromCheckoutSessionAsync(
        int checkoutSessionId);

    Task<CheckoutSession> ApplyCouponToCheckoutAsync(
        int checkoutSessionId,
        int couponId);

    Task<CheckoutSession> RemoveCouponFromCheckoutAsync(
        int checkoutSessionId);


    Task<CheckoutSession> ApplyVoucherCalculationAsync(CheckoutSession session);
    
    Task<CheckoutSession> RemoveVoucherCalculationAsync(int voucherId, CheckoutSession session);
    Task<CheckoutSession> ApplyCouponCalculationAsync(
        CheckoutSession session);

    Task<CheckoutSession> RemoveCouponCalculationAsync(
        CheckoutSession session);

    Task<CheckoutSession> ChangingUserAddressCalculationAsync(
        CheckoutSession session);

    Task<CheckoutSession> ChangingShipmentMethodCalculationAsync(
        CheckoutSession session);

    Task<CheckoutSession> RebuildAsync(
        CheckoutSession session,
        CheckoutReconcileResultDto reconcileResult);
}