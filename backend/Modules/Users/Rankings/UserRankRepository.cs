using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class UserRankRepository : BaseRepository<UserRank>, IUserRankRepository
{
    public UserRankRepository(StoreDbContext _context) : base(_context)
    {
        
    }
     public async Task<List<User>> GetUsersByRankIdAsync(int rankId)
    {
        return await _dbSet
            .Where(x =>
                x.RankId == rankId &&
                x.ExpiredAt == null)
            .Select(x => x.User)
            .ToListAsync();
    }

    public async Task<List<UserRank>> GetAllUserRanksAsync()
    {
        return await _dbSet
            .Include(x => x.User)
            .Include(x => x.Rank)
            .ToListAsync();
    }

    public async Task<UserRank?> GetCurrentUserRankAsync(int userId)
    {
        return await _dbSet
            .Include(x => x.User)
            .Include(x => x.Rank)
            .FirstOrDefaultAsync(x =>
                x.UserId == userId &&
                x.ExpiredAt == null);
    }

    public async Task<List<UserRank>> GetUserRankHistoryAsync(
        int userId)
    {
        return await _dbSet
            .Include(x => x.User)
            .Include(x => x.Rank)
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.RecentUpRankAt)
            .ToListAsync();
    }




    public Task<bool> AnyForRankAsync(int rankId) =>
        _dbSet.AnyAsync(x => x.RankId == rankId);
}
