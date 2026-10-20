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

    // Trước s15 lọc nhầm theo UserId (trả wishlist của user có Id = productId) và không Include User
    public async Task<List<WishList>> GetByProductIdAsync(int productId)
    {
        return await _dbSet.AsNoTracking()
            .Where(x => x.ProductId == productId)
            .Include(x => x.User).ThenInclude(x => x.Role)
            .ToListAsync();
    }

    // Số người đã thêm sản phẩm vào wishlist: công khai (không lộ ai)
    public Task<int> CountByProductIdAsync(int productId) =>
        _dbSet.CountAsync(x => x.ProductId == productId);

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