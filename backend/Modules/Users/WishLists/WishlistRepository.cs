using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class WishlistRepository : BaseRepository<WishList>, IWishlistRepository
{
    public WishlistRepository(StoreDbContext context)
        : base(context)
    {
    }

    public async Task<List<WishList>> GetByUserIdAsync(int userId)
    {
        // Kèm sản phẩm (tên, ảnh, giá) cho danh sách; trước s12 không Include → NRE
        return await _dbSet
            .Where(x=>x.UserId == userId)
            .Include(x => x.Product).ThenInclude(x => x.ProductImages)
            .Include(x => x.Product).ThenInclude(x => x.ProductVariants)
            .ToListAsync();
    }

    public async Task<List<WishList>> GetByProductIdAsync(int userId)
    {
        return await _dbSet.Where(x=>x.UserId == userId).ToListAsync();
    }

    public async Task<List<WishList>> GetAllWishListItems()
    {
        return await _dbSet.Include(x=>x.Product)
        .ThenInclude(x=>x.ProductImages)
        .Include(x=>x.Product)
        .ThenInclude(x=>x.ProductVariants)
        .ToListAsync();
    }

    public async Task<WishList?>GetByUserIdAndProductIdAsync(int userId, int productId)
    {
        return await _dbSet.FirstOrDefaultAsync(x=>x.UserId == userId && x.ProductId == productId);
    }
}