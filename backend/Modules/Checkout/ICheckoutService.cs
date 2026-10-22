public interface ICheckoutService
{
    // Mua ngay 1 sản phẩm
    Task<CheckoutResultDto> CheckoutItemAsync(int productVariantId, CheckoutItemDto dto);

    // Checkout các CartItem đã chọn (dựa trên CartCalculationCache trong Redis)
    Task<CheckoutResultDto> CheckoutMyCartAsync();

    // Thao tác trên checkout session đã tạo (của user hiện tại)
    Task<CheckoutResultDto> GetCheckoutAsync(Guid checkoutSessionId);

    Task<CheckoutResultDto> ChangeShippingInsuranceAsync(Guid checkoutSessionId, bool enabled);

    // s15q: điểm thưởng (áp sau khuyến mại + voucher)
    Task<CheckoutLoyaltyOptionsDto> GetLoyaltyOptionsAsync(Guid checkoutSessionId);
    Task<CheckoutResultDto> ApplyLoyaltyPointsAsync(Guid checkoutSessionId, int points);

    Task<CheckoutResultDto> ChangeShippingMethodAsync(
        Guid checkoutSessionId,
        ChangeCheckoutShippingMethodRequest request);

    Task<CheckoutResultDto> ChangePaymentMethodAsync(
        Guid checkoutSessionId,
        int paymentMethodId);

    Task<CheckoutResultDto> ChangeAddressAsync(
        Guid checkoutSessionId,
        int userAddressId);

    Task<CheckoutResultDto> ApplyPromotionAsync(
        Guid checkoutSessionId,
        PromotionImplementation implementation);

    Task<CheckoutResultDto> RemovePromotionAsync(
        Guid checkoutSessionId,
        PromotionImplementation implementation);
}
