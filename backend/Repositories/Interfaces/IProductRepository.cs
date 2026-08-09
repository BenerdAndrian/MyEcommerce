using ef;
using es;

public interface IProductRepository
    : IBaseRepository<Product>
{
    Task<Product?> GetByNameAsync(string productName);

    Task<bool> ExistsAsync(int productId);
}