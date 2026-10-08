using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class ProductOptionRepository
    : BaseRepository<ProductOptions>,
      IProductOptionRepository
{
   public ProductOptionRepository(StoreDbContext context)
        : base(context)
    {
    }
    public async Task<List<ProductOptions>>GetProductOptionByIdsAsync(List<int> optionIds)
    {
        return await _dbSet.Where(x=>optionIds.Contains(x.ProductOptionID)).ToListAsync();
    }
    public async Task<List<ProductOptions>> GetByProductIdAsync(
        int productId)
    {
        return await _dbSet
            .Where(x => x.ProductID == productId)
            .ToListAsync();
    }

    public async Task<bool> ExistsAsync(
        int productId,
        string optionName)
    {
        return await _dbSet
            .AnyAsync(x =>
                x.ProductID == productId &&
                x.OptionName == optionName);
    }
}