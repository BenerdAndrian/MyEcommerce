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
        return await _dbSet.Include(x => x.user).Where(x => x.UserID == userId).ToListAsync();
    }
    public async Task<List<Rating>> GetByProductIdAsync(int productId)
    {
        // response cần tên/avatar người đánh giá (trước đây thiếu Include → 500 khi đã có đánh giá)
        return await _dbSet.Include(x => x.user).Where(x => x.ProductID == productId).ToListAsync();
    }
    public async Task<Rating?> GetRatingById(int id)
    {
        return await _dbSet.Include(x => x.user).FirstOrDefaultAsync(x => x.Id == id);
    }
   
        public async Task<List<Rating>> GetAllRatingsAsync()
    {
        return await _dbSet
            .Include(x => x.Product)
            .Include(x => x.user)
            .ToListAsync();
    }

}