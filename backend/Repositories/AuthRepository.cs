using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class AuthRepository{
    private readonly StoreDbContext _DbContext;
    
    public AuthRepository(StoreDbContext dbcontext)
    {
        _DbContext = dbcontext;
    }
    public async Task<User?> getUserByUsername(string username)
    {
        var user = await _DbContext.Users.FirstOrDefaultAsync(x=>x.UserName == username);
        return user;
    }

    public async Task addUser(User user)
    {
        await _DbContext.Users.AddAsync(user);
        await _DbContext.SaveChangesAsync();
    }
}