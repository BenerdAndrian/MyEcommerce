using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class AuthRepository : BaseRepository
{
    
    public AuthRepository(StoreDbContext dbcontext) : base(dbcontext)
    {
    }
    public async Task<User?> GetUserByUsername(string username)
    {
        var user = await _storeDbContext.Users.FirstOrDefaultAsync(x=>x.UserName == username);
        return user;
    }

    public async Task<User?> GetUserByEmail(string email)
    {
        var user = await _storeDbContext.Users.FirstOrDefaultAsync(x=>x.Email == email);
        return user;
    }

    public async Task AddUser(User user)
    {
        await _storeDbContext.Users.AddAsync(user);
        await _storeDbContext.SaveChangesAsync();
    }
}