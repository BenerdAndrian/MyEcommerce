using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class UserRepository : BaseRepository
{

    public UserRepository(StoreDbContext dbcontext) : base(dbcontext)
    {
      
    }

    public async Task<List<User>> GetUsers()
    {
        var users = await _storeDbContext.Users.ToListAsync();
        return users;
    }

    public async Task<User?> GetUserById(int id)
    {
        var user = await _storeDbContext.Users.FirstOrDefaultAsync(u => u.UserID == id);
        return user;
    }

    public async Task DeleteUserById(int id)
    {
        await _storeDbContext.Users.Where(u => u.UserID == id).ExecuteDeleteAsync();
    }

    public async Task<User?> updateUserById(int id, UpdateUserDto updateUserDto)
    {
        var user =await _storeDbContext.Users.FirstOrDefaultAsync(u => u.UserID == id);
        if (user == null) return null;
        user.UserName = updateUserDto.UserName;
        user.Email = updateUserDto.Email;
        user.RoleID = updateUserDto.RoleID;
        await _storeDbContext.SaveChangesAsync();
        return user;
    }
    
    
    
}