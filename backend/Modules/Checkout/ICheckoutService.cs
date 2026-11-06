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

    // Voucher trong ví cho phiên này: áp được / tiết kiệm / lý do, gợi ý tốt nhất (CheckoutService.Vouchers)
    Task<List<CheckoutVoucherOptionDto>> GetVoucherOptionsAsync(Guid checkoutSessionId);
    Task<CheckoutResultDto> ApplyLoyaltyPointsAsync(Guid checkoutSessionId, int points);

    // s15r: ghi chú của khách cho cả đơn / 1 dòng hàng (null hoặc rỗng = xóa)
    Task<CheckoutResultDto> SetCustomerNoteAsync(Guid checkoutSessionId, string? note);
    Task<CheckoutResultDto> SetItemNoteAsync(Guid checkoutSessionId, int productVariantId, string? note);

    // s15r: add-on của 1 dòng (thay cả bộ, rỗng = bỏ hết)
    Task<CheckoutResultDto> SetItemAddOnsAsync(Guid checkoutSessionId, int productVariantId, List<AddOnSelectionInput> selections);
    // s15v 1d-online: theo dòng phiên (một món nhiều dòng cấu hình)
    Task<CheckoutResultDto> SetLineNoteAsync(Guid checkoutSessionId, int lineId, string? note);
    Task<CheckoutResultDto> SetLineAddOnsAsync(Guid checkoutSessionId, int lineId, List<AddOnSelectionInput> selections);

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
    // 1d-online: tùy chọn chế biến của dòng (khác mặc định)
    public List<int>? ModifierOptionIds { get; set; }
}

// 1d-online: một dòng trước khi dựng phiên (từ giỏ / quầy): cấu hình riêng; CartItemId để xóa đúng dòng giỏ sau khi đặt
public sealed record CheckoutLineDraft(int ProductVariantId, int Quantity, IReadOnlyList<int>? ModifierOptionIds, List<AddOnSelectionInput> AddOns, int? CartItemId);
