public interface ICheckoutService
{
    // Mua ngay 1 sản phẩm
    Task<CheckoutResultDto> CheckoutItemAsync(int productVariantId, CheckoutItemDto dto);

    // Checkout các CartItem đã chọn (dựa trên CartCalculationCache trong Redis)
    Task<CheckoutResultDto> CheckoutMyCartAsync();
    // s15v O3-2: chỉ khi quầy đặt hộ (CounterCheckoutContext) — phiên nhiều dòng không từ giỏ
    Task<CheckoutResultDto> CheckoutLinesAsync(List<CheckoutLineInput> lines);

    // Thao tác trên checkout session đã tạo (của user hiện tại)
    Task<CheckoutResultDto> GetCheckoutAsync(Guid checkoutSessionId);

    Task<CheckoutResultDto> ChangeShippingInsuranceAsync(Guid checkoutSessionId, bool enabled);

    // s15q: điểm thưởng (áp sau khuyến mại + voucher)
    Task<CheckoutLoyaltyOptionsDto> GetLoyaltyOptionsAsync(Guid checkoutSessionId);
    Task<CheckoutResultDto> ApplyLoyaltyPointsAsync(Guid checkoutSessionId, int points);

    // s15r: ghi chú của khách cho cả đơn / 1 dòng hàng (null hoặc rỗng = xóa)
    Task<CheckoutResultDto> SetCustomerNoteAsync(Guid checkoutSessionId, string? note);
    Task<CheckoutResultDto> SetItemNoteAsync(Guid checkoutSessionId, int productVariantId, string? note);

    // s15r: add-on của 1 dòng (thay cả bộ, rỗng = bỏ hết)
    Task<CheckoutResultDto> SetItemAddOnsAsync(Guid checkoutSessionId, int productVariantId, List<AddOnSelectionInput> selections);

    Task<CheckoutResultDto> ChangeShippingMethodAsync(
        Guid checkoutSessionId,
        ChangeCheckoutShippingMethodRequest request);

    Task<CheckoutResultDto> ChangePaymentMethodAsync(
        Guid checkoutSessionId,
        int paymentMethodId);

    // s15v CC1a: cửa hàng nhận được cả đơn (đủ hàng) + đổi cách nhận hàng
    Task<List<PickupStoreSnapshot>> GetPickupStoresAsync(Guid checkoutSessionId);
    Task<CheckoutResultDto> ChangeFulfilmentAsync(Guid checkoutSessionId, ChangeCheckoutFulfilmentRequest request);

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

public class CheckoutLineInput
{
    public int ProductVariantId { get; set; }
    public int Quantity { get; set; }
    public List<AddOnSelectionInput>? AddOns { get; set; }
}
