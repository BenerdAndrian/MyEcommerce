// Tính lại checkout session sau mỗi thao tác của khách (áp/bỏ mã, đổi địa chỉ / phương thức / bảo hiểm); đọc/ghi Redis ở CheckoutService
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
}
