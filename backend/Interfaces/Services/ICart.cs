public interface ICartService
{

    Task<List<CartItemResponseDto>> GetCartItemsAsync();
    Task<CartItemResponseDto> AddItemToCartAsync(AddToCartDto dto);
    Task<CartItemResponseDto> UpdateCartItemQuantityAsync(int cartItemId, UpdateCartItemQuantityDto dto);
    Task DeleteAllCartItemsByIdAsync();
    Task DeleteAllCartItemsCore();
    Task DeleteCartItemByIdAsync(int cartItemId);
}