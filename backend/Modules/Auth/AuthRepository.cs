using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class AuthRepository : BaseRepository<User>, IAuthRepository
{
    public AuthRepository(StoreDbContext storeDbContext)
           : base(storeDbContext)
    {
    }

    public async Task<User?> GetUserByUsernameAsync(string username)
    {
        var user = await _dbSet.FirstOrDefaultAsync(x => x.UserName == username);
        return user;
    }

    public async Task<User?> GetUserByEmailAsync(string email)
    {
        var user = await _dbSet.FirstOrDefaultAsync(x => x.Email == email);
        return user;
    }

}