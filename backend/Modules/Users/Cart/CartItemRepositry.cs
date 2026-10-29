using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class CartItemRepository : BaseRepository<CartItem>, ICartItemRepository
{
    public CartItemRepository(StoreDbContext context) : base(context){}
    public async Task<List<CartItem>?>GetCartItemsByCartId(int cartId)
    {
        // Kèm thông tin sản phẩm cho response giỏ hàng (tên, giá, ảnh, option)
        return await _dbSet
            .Where(x => x.CartID == cartId)
            .Include(x => x.ProductVariants)
                .ThenInclude(x => x.Product)
            .Include(x => x.ProductVariants)
                .ThenInclude(x => x.ProductImages)
            .Include(x => x.ProductVariants)
                .ThenInclude(x => x.Product)
                    .ThenInclude(x => x.ProductImages)   // ảnh chung của sản phẩm (ProductImageRules)
            .Include(x => x.ProductVariants)
                .ThenInclude(x => x.ProductVariantValues)
                    .ThenInclude(x => x.OptionValue)
                        .ThenInclude(x => x.ProductOptions)
            .AsSplitQuery()
            .ToListAsync();
    }

    // s15v 1d-online: mọi dòng của một món trong giỏ (mỗi dòng một cấu hình)
    public async Task<List<CartItem>> GetByCartIdAndVariantAsync(int cartId, int productVariantId) =>
        await _dbSet.Include(x => x.Modifiers).Where(x => x.ProductVariantID == productVariantId && x.CartID == cartId).ToListAsync();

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
        x.Id == cartItemId);
}

    public async Task<List<CartItem>> GetCartItemsByIdsAsync(
        int cartId,
        List<int> cartItemIds)
    {
        if (cartItemIds.Count == 0)
            return [];

        return await _dbSet
            .Where(x =>
                x.CartID == cartId &&
                cartItemIds.Contains(x.Id))
            .ToListAsync();
    }
}