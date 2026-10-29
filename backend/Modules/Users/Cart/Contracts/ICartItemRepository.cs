using es;

public interface ICartItemRepository : IBaseRepository<CartItem>
{
    Task<List<CartItem>?>GetCartItemsByCartId(int userId);
    Task<CartItem?> GetByCartIdAndProductVariantIdAsync(int cartId, int productVariantId);
    // s15v 1d-online: mọi dòng (cấu hình) của một món trong giỏ
    Task<List<CartItem>> GetByCartIdAndVariantAsync(int cartId, int productVariantId);
     Task DeleteByCartIdAsync(int cartId);
     public Task<CartItem?> GetByCartIdAndIdAsync(int cartId, int cartItemId);
     Task<List<CartItem>> GetCartItemsByIdsAsync(int cartId, List<int> cartItemIds);
}