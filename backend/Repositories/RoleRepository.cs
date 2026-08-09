using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class RoleRepository
    : BaseRepository<Role>,
      IRoleRepository
{
     public RoleRepository(StoreDbContext context)
        : base(context)
    {
    }
}