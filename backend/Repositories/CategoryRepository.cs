using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class CategoryRepository
    : BaseRepository<Category>,
      ICategoryRepository
{
    public CategoryRepository(StoreDbContext storeDbContext)
        : base(storeDbContext)
    {
    }
    
    public async Task<List<Category>> GetAllCategoriesByProductIds(List<int> ProductIds)
    {
        return await _dbSet.Include(x => x.Products)

                           .Where(x => x.Products.Any(product => ProductIds.Contains(product.ProductID))).ToListAsync();
    }

    public async Task<bool> ExistsAsync(int categoryId)
    {
        return await _dbSet
            .AnyAsync(c => c.CategoryID == categoryId);
    }
    public async
    public async Task<Category?> GetByNameAsync(string categoryName)
    {
        return await _dbSet
            .FirstOrDefaultAsync(c => c.CategoryName == categoryName);
    }
}