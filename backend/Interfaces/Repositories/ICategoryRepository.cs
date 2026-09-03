using es;

public interface ICategoryRepository : IBaseRepository<Category>
{
    Task<List<Category>> GetAllCategoriesByProductIds(List<int> ProductIds);
    Task<bool> ExistsAsync(int categoryId);

    Task<Category?> GetByNameAsync(string categoryName);
}