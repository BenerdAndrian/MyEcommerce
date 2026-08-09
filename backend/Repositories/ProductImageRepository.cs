using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class ProductImageRepository
    : BaseRepository<ProductImage>,
      IProductImageRepository
{
   public ProductImageRepository(StoreDbContext context)
        : base(context)
    {
    }

    public async Task<List<ProductImage>> GetByProductIdAsync(
        int productId)
    {
        return await _dbSet
            .Where(x => x.ProductID == productId)
            .ToListAsync();
    }

    public async Task<bool> ExistsAsync(int productImageId)
    {
        return await _dbSet
            .AnyAsync(x => x.ProductImageID == productImageId);
    }

    public async Task<ProductImage?> GetPrimaryByProductIdAsync(
        int productId)
    {
        return await _dbSet
            .FirstOrDefaultAsync(x =>
                x.ProductID == productId &&
                x.IsPrimary);
    }

    public async Task<List<ProductImage>> GetProductImgByIDAsync(int productID)
    {
        return await _dbSet.Where(x=>x.ProductID == productID).ToListAsync();
    }

    public async Task ClearPrimaryAsync(int productId)
    {
        await _dbSet
            .Where(x =>
                x.ProductID == productId &&
                x.IsPrimary)
            .ExecuteUpdateAsync(setters =>
                setters.SetProperty(x => x.IsPrimary, false));
    }
}