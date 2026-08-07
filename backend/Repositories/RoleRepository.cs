using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class RoleRepository : BaseRepository
{

    public RoleRepository(StoreDbContext dbContext) : base(dbContext)
    {
      
    }

    public async Task<List<Role>> GetRoles()
    {
        return await _storeDbContext.Roles.ToListAsync();
    }

    public async Task<Role?> GetRoleById(int id)
    {
        return await _storeDbContext.Roles
            .FirstOrDefaultAsync(r => r.RoleID == id);
    }
}