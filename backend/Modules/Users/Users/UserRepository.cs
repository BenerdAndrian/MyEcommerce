using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class UserRepository
    : BaseRepository<User>,
      IUserRepository
{
    public UserRepository(StoreDbContext context)
        : base(context)
    {
    }

    // Rank hiện tại của user = UserRank có ExpiredAt == null.
    // Trả về RankId, 0 nếu user chưa có rank.
    public async Task<int> GetUserRankAsync(int userId)
    {
        return await _storeDbContext.Set<UserRank>()
            .AsNoTracking()
            .Where(x => x.UserId == userId && x.ExpiredAt == null)
            .OrderByDescending(x => x.RecentUpRankAt)
            .Select(x => x.RankId)
            .FirstOrDefaultAsync();
    }

    public async Task<User?> GetByUsernameAsync(string username)
    {
        return await _dbSet
            .FirstOrDefaultAsync(x => x.UserName == username);
    }

    public async Task<User?> GetByEmailAsync(string email)
    {
        return await _dbSet
            .FirstOrDefaultAsync(x => x.Email == email);
    }

    public async Task<bool> ExistsByEmailAsync(
        string email,
        int? excludeUserId = null)
    {
        return await _dbSet.AnyAsync(x =>
            x.Email == email &&
            (!excludeUserId.HasValue ||
             x.Id != excludeUserId.Value));
    }
}