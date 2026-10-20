public interface IWishlistService
{
    Task<List<WishlistItemResponseDto>> GetMyWishlist();

    Task<WishlistItemResponseDto> AddProductToWishlist(
        AddWishlistItemDto dto);

    Task RemoveProductFromWishlist(int productId);

    Task<WishlistResponseDto> GetWishlistByUserId(int userId);

    Task<IEnumerable<UserResponseDto>> GetUsersByProductId(int productId);
    Task<int> CountByProductIdAsync(int productId);
}