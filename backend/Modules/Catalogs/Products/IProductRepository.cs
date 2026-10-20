using ef;
using es;

public interface IProductRepository
    : IBaseRepository<Product>
{
    Task<Product?> GetByNameAsync(string productName);
    Task<Product?>GetProductByIdAsync(int productId);

    Task<bool> ExistsAsync(int productId);

    Task<PagedResult<ProductPageRow>> QueryProductPageAsync(ProductQueryDto request, bool sellableOnly);
    Task<List<Product>> GetForListingAsync(IReadOnlyCollection<int> productIds);
}