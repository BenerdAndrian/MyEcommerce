using ef;
using Microsoft.EntityFrameworkCore;

public class AttributeRepository
    : BaseRepository<Attribute>,
      IAttributeRepository
{

    public AttributeRepository(StoreDbContext context)
        : base(context)
    {
        
    }

    public async Task<Attribute?> GetByNameAsync(string name)
    {
        return await _dbSet
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Name == name);
    }

    public async Task<bool> ExistsByNameAsync(
        string name,
        int? excludeId = null)
    {
        var query = _dbSet.AsQueryable();

        query = query.Where(x => x.Name == name);

        if (excludeId.HasValue)
        {
            query = query.Where(x => x.Id != excludeId.Value);
        }

        return await query.AnyAsync();
    }
}