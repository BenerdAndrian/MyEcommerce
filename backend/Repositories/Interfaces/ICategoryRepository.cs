using es;

public interface ICategoryRepository : IBaseRepository<Category>
{
    Task<bool> ExistsAsync(int categoryId);

    Task<Category?> GetByNameAsync(string categoryName);
}