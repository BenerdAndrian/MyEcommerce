using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class CancelRequestRepository : BaseRepository<CancellationRequest>, ICancelRequestRepository
{
    public CancelRequestRepository(StoreDbContext context) : base(context){}
    public async Task<List<CancellationRequest>> GetByUserIdAsync(int userId)
    {
        return await _dbSet.Where(x=>x.UserID == userId).ToListAsync();
    }
}