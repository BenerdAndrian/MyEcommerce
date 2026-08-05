using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class UserRepository
{
    private readonly StoreDbContext _Dbcontext;

    public UserRepository(StoreDbContext dbcontext)
    {
        _Dbcontext = dbcontext;
    }

    public async Task<List<User>> GetUsers()
    {
        var users = await _Dbcontext.Users.ToListAsync();
        return users;
    }

    public async Task<User?> GetUserById(int id)
    {
        var user = await _Dbcontext.Users.FirstOrDefaultAsync(u => u.UserID == id);
        return user;
    }

    public async Task DeleteUserById(int id)
    {
        await _Dbcontext.Users.Where(u => u.UserID == id).ExecuteDeleteAsync();
    }

    public async Task<User?> updateUserById(int id, UpdateUserDto updateUserDto)
    {
        var user =await _Dbcontext.Users.FirstOrDefaultAsync(u => u.UserID == id);
        if (user == null) return null;
        user.UserName = updateUserDto.UserName;
        user.Email = updateUserDto.Email;
        user.RoleID = updateUserDto.RoleID;
        await _Dbcontext.SaveChangesAsync();
        return user;
    }
    
    
    
}