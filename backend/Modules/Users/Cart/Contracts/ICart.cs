public interface ICartService
{
    Task<List<CartItemResponseDto>> GetCartItemsAsync();
    Task<CartItemResponseDto> AddItemToCartAsync(AddToCartDto dto);

    // Trả về null nếu CartItem không được chọn (không cần tính lại promotion)
    Task<CartCalculationResponseDto?> UpdateCartItemQuantityAsync(
        int cartItemId,
        UpdateCartItemQuantityRequest request);

    Task<CartCalculationResponseDto?> RemoveCartItemAsync(
        int cartItemId,
        List<int> selectedCartItemIds,
        List<PromotionImplementation> implementations);

    Task<CartCalculationResponseDto> SelectCartItemsAsync(
        List<int> cartItemIds,
        List<PromotionImplementation> implementations);

    Task<CartCalculationResponseDto> ApplyVoucherOrCouponAsync(
        List<PromotionImplementation> implementations,
        PromotionImplementation newImplementation);

    Task DeleteAllCartItemsByIdAsync();
    Task DeleteAllCartItemsCore();
    // s15v 1d-online: đổi tùy chọn chế biến của một dòng giỏ
    Task<CartItemResponseDto> SetItemModifiersAsync(int cartItemId, List<int>? optionIds);
}
