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
             x.UserID != excludeUserId.Value));
    }
}