using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class CategoryRepository
{
    private readonly StoreDbContext _storeDbContext;

    public CategoryRepository(StoreDbContext storeDbContext)
    {
        _storeDbContext = storeDbContext;
    }
    public async Task<List<Category>> GetAllCategories()
    {
        var categories = await _storeDbContext.Categories.ToListAsync();
        return categories;
    }

    public async Task CreateCategory(Category categoryData)
    {
        await _storeDbContext.Categories.AddAsync(categoryData);
        await _storeDbContext.SaveChangesAsync();
    }

    public async Task<Category?> UpdateCategory(Category categoryData)
    {
        var category = await _storeDbContext.Categories.FirstOrDefaultAsync(c => c.CategoryID == categoryData.CategoryID);
        category.CategoryName = categoryData.CategoryName;
        category.CategoryDescription = categoryData.CategoryDescription;
        await _storeDbContext.SaveChangesAsync();
        return category;
    }
    public async Task<bool> IsCategoryExist(int categoryID)
    {
        return await _storeDbContext.Categories.AnyAsync(c => c.CategoryID == categoryID);
       
    }
    public async Task<Category?> GetCategoryByName(string categoryName)
    {
        return await _storeDbContext.Categories
            .FirstOrDefaultAsync(c => c.CategoryName == categoryName);
    }
    public async Task<Category?> GetCategoryById(int id)
    {
        var category = await _storeDbContext.Categories.FirstOrDefaultAsync(c => c.CategoryID == id);
        return category;
    }

    public async Task DeleteCategory(int id)
    {
        await _storeDbContext.Categories.Where(c => c.CategoryID == id).ExecuteDeleteAsync();
    }
}