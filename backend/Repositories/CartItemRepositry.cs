using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class CartItemRepository : BaseRepository<CartItem>, ICartItemRepository
{
    public CartItemRepository(StoreDbContext context) : base(context){}
    public async Task<List<CartItem>?>GetCartItemsByCartId(int cartId)
    {
        return await _dbSet.Where(x=>x.CartID == cartId).ToListAsync();
    }

    public async Task<CartItem?> GetByCartIdAndProductVariantIdAsync(int cartId, int productVariantId)
    {
        return await _dbSet.FirstOrDefaultAsync(x=>x.ProductVariantID == productVariantId && x.CartID ==cartId);
    }

    public async Task DeleteByCartIdAsync(int cartId)
    {
        var cartItems = await _dbSet.Where(cart => cart.CartID ==cartId).ToListAsync();
         _dbSet.RemoveRange(cartItems);
    }

    public async Task<CartItem?> GetByCartIdAndIdAsync(
    int cartId,
    int cartItemId)
{
    return await _dbSet.FirstOrDefaultAsync(x =>
        x.CartID == cartId &&
        x.CartItemID == cartItemId);
}
}