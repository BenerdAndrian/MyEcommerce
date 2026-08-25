using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class RatingRepository : BaseRepository<Rating>, IRatingRepository
{
    public RatingRepository(StoreDbContext context)
        : base(context)
    {
    }
    public async Task<List<Rating>?> getByUserIdAsync(int userId)
    {
        return await _dbSet.Where(x => x.UserID == userId).ToListAsync();
    }
    public async Task<List<Rating>> GetByProductIdAsync(int productId)
    {
        return await _dbSet.Where(x => x.ProductID == productId).ToListAsync();
    }
    public async Task<Rating?> GetRatingById(int id)
    {
        return await _dbSet.FirstOrDefaultAsync(x => x.RatingID == id);
    }
   
        public async Task<List<Rating>> GetAllRatingsAsync()
    {
        return await _dbSet
            .Include(x => x.Product)
            .Include(x => x.user)
            .ToListAsync();
    }

}