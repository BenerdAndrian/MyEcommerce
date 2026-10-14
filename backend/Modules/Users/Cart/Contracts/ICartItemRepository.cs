using es;

public interface ICartItemRepository : IBaseRepository<CartItem>
{
    Task<List<CartItem>?>GetCartItemsByCartId(int userId);
    Task<CartItem?> GetByCartIdAndProductVariantIdAsync(int cartId, int productVariantId);
     Task DeleteByCartIdAsync(int cartId);
     public Task<CartItem?> GetByCartIdAndIdAsync(int cartId, int cartItemId);
     Task<List<CartItem>> GetCartItemsByIdsAsync(int cartId, List<int> cartItemIds);
}