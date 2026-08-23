using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class CartRepository : BaseRepository<Cart>, ICartRepository
{
    public CartRepository(StoreDbContext context) : base(context){}
    public async Task<Cart?> GetByUserIdAsync(int userId)
    {
        return await _dbSet.Include(x=>x.CartItems).FirstOrDefaultAsync(x=>x.UserID == userId);
    }
}