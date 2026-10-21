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
        return await _dbSet.Where(x=>optionIds.Contains(x.Id)).ToListAsync();
    }
    public async Task<List<ProductOptions>> GetByProductIdAsync(
        int productId)
    {
        return await _dbSet
            .Where(x => x.ProductID == productId)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Id)
            .ToListAsync();
    }

    // Option + value của sản phẩm (tracked) cho thêm / bỏ option
    public async Task<ProductOptions?> GetWithValuesAsync(int productOptionId)
    {
        return await _dbSet
            .Include(x => x.OptionValues)
            .FirstOrDefaultAsync(x => x.Id == productOptionId);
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