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

    Task<CheckoutSession> ChangeUserAddressAsync(
        int checkoutSessionId,
        int addressId);

    Task<CheckoutSession> ChangePaymentMethodAsync(
        int checkoutSessionId,
        string paymentMethod);

    Task<CheckoutSession> ChangeShipmentMethodAsync(
        int checkoutSessionId,
        string shipmentMethod);
}