public interface ICheckoutCalculationService
{
    Task<CheckoutSession> ApplyVoucherToCheckoutAsync

    Task < CheckoutSession > RemoveVoucherFromCheckoutSessionAsync
     Task<CheckoutSession> ApplyCouponToCheckoutAsync
     Task < CheckoutSession > RemoveCouponFromCheckoutAsync
     Task<CheckoutSession> ChangeUserAddress
     Task < CheckoutSession > ChangePaymentMethod
      Task<CheckoutSession> ChangeShipmentMethod
}