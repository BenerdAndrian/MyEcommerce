using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class OptionValueRepository
    : BaseRepository<OptionValue>,
      IOptionValueRepository
{
    public OptionValueRepository(StoreDbContext context)
        : base(context)
    {
    }

    public async Task <List<OptionValue>> GetByIdWithProductOptionsAsync(List<int> optionValueIds)
    {
        return await _dbSet.Include(x=>x.ProductOptions)
        .Where(x=>optionValueIds
        .Contains(x.Id))
        .ToListAsync();
    }

    public async Task<List<OptionValue>> GetByProductOptionIdAsync(
        int productOptionId)
    {
        return await _dbSet
            .Where(x => x.ProductOptionID == productOptionId)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Id)
            .ToListAsync();
    }


    public async Task<List<OptionValue>> GetByIdsAsync(List<int> ids)
    {
        return await _dbSet.Include(x=>x.ProductOptions).Where(x=>ids.Contains(x.Id)).ToListAsync();
    }
    
    public async Task<bool> ExistsAsync(
        int productOptionId,
        string value)
    {
        return await _dbSet
            .AnyAsync(x =>
                x.ProductOptionID == productOptionId &&
                x.Value == value);
    }
}