using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class AuthRepository{
    private readonly StoreDbContext _DbContext;
    
    public AuthRepository(StoreDbContext dbcontext)
    {
        _DbContext = dbcontext;
    }
    public async Task<User?> GetUserByUsername(string username)
    {
        var user = await _DbContext.Users.FirstOrDefaultAsync(x=>x.UserName == username);
        return user;
    }

    public async Task<User?> GetUserByEmail(string email)
    {
        var user = await _DbContext.Users.FirstOrDefaultAsync(x=>x.Email == email);
        return user;
    }

    public async Task AddUser(User user)
    {
        await _DbContext.Users.AddAsync(user);
        await _DbContext.SaveChangesAsync();
    }
}