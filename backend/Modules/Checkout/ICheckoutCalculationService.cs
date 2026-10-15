// Tính lại checkout session; các thao tác đọc/ghi Redis nằm ở CheckoutReconcileService
public interface ICheckoutCalculationService
{
    Task<CheckoutSession> ApplyVoucherCalculationAsync(CheckoutSession session);

    Task<CheckoutSession> RemoveVoucherCalculationAsync(int voucherId, CheckoutSession session);

    Task<CheckoutSession> ApplyCouponCalculationAsync(
        CheckoutSession session);

    Task<CheckoutSession> RemoveCouponCalculationAsync(
        int couponId,
        CheckoutSession session);

    Task<CheckoutSession> ChangingUserAddressCalculationAsync(
        CheckoutSession session);

    Task<CheckoutSession> ChangingShipmentMethodCalculationAsync(
        CheckoutSession session);

    Task<CheckoutSession> ChangingShippingInsuranceCalculationAsync(
        CheckoutSession session);

    Task<CheckoutSession> RebuildAsync(
        CheckoutSession session,
        CheckoutReconcileResultDto reconcileResult);
}
