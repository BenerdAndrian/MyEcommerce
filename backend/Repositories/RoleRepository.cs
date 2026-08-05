using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class RoleRepository
{
    private readonly StoreDbContext _dbContext;

    public RoleRepository(StoreDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<List<Role>> GetRoles()
    {
        return await _dbContext.Roles.ToListAsync();
    }

    public async Task<Role?> GetRoleById(int id)
    {
        return await _dbContext.Roles
            .FirstOrDefaultAsync(r => r.RoleID == id);
    }
}