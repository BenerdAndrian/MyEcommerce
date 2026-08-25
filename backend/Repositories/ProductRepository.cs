using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class ProductRepository
    : BaseRepository<Product>,
      IProductRepository
{
    public ProductRepository(StoreDbContext context)
       : base(context)
    {
    }

    public async Task<Product?> GetProductByIdAsync(int productId)
    {
        return await _dbSet.Include(x => x.ProductVariants).FirstOrDefaultAsync(x => x.ProductID == productId);
    }

    public async Task<Product?> GetByNameAsync(string productName)
    {
        return await _dbSet
            .FirstOrDefaultAsync(x =>
                x.ProductName == productName);
    }

    public async Task<bool> ExistsAsync(int productId)
    {
        return await _dbSet
            .AnyAsync(x =>
                x.ProductID == productId);
    }
}