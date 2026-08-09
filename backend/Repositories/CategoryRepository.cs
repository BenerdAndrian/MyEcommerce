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

    public async Task<bool> ExistsAsync(int categoryId)
    {
        return await _dbSet
            .AnyAsync(c => c.CategoryID == categoryId);
    }

    public async Task<Category?> GetByNameAsync(string categoryName)
    {
        return await _dbSet
            .FirstOrDefaultAsync(c => c.CategoryName == categoryName);
    }
}