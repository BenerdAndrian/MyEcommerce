using es;

public interface IWishlistRepository : IBaseRepository<WishList>
{
    Task<List<WishList>> GetAllWishListItems();
    Task<WishList?>GetByUserIdAndProductIdAsync(int userId, int productId);
    Task<List<WishList>> GetByUserIdAsync(int userId);
    Task<List<WishList>> GetByProductIdAsync(int userId);
    Task<int> CountByProductIdAsync(int productId);
}
