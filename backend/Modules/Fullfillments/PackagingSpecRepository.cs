using ef;
using Microsoft.EntityFrameworkCore;

public class PackagingSpecRepository
    : BaseRepository<PackagingSpec>,
      IPackagingSpecRepository
{
    public PackagingSpecRepository(StoreDbContext context)
        : base(context)
    {
    }

    public async Task<PackagingSpec?> GetByProductIdAsync(
        int productId)
    {
        return await _dbSet
            .FirstOrDefaultAsync(x =>
                x.ProductId == productId);
    }

    public async Task<List<PackagingSpec>> GetByIdsAsync(
    List<int> ids)
    {
        return await _dbSet
            .Where(x => ids.Contains(x.Id))
            .ToListAsync();
    }
    
    public async Task<PackagingSpec?> GetByProductVariantIdAsync(
        int productVariantId)
    {
        return await _dbSet
            .FirstOrDefaultAsync(x =>
                x.ProductVariantId == productVariantId);
    }
    public async Task<PackagingSpec?> GetByProductVariantIdAndMaxApplicableQuantity(
    int productVariantId,
    int maxQuantity)
    {
        return await _dbSet
            .Where(x =>
                x.ProductVariantId == productVariantId &&
                x.Quantity <= maxQuantity)
            .OrderByDescending(x => x.Quantity)
            .FirstOrDefaultAsync();
    }
    public async Task<PackagingSpec?> GetByProductVariantIdAndQuantity(int productVariantId, int quantity)
    {
        return await _dbSet.FirstOrDefaultAsync(x => x.ProductVariantId == productVariantId && x.Quantity == quantity);
    }

    public async Task<PackagingSpec?> GetByProductVariantOrProductId(
        int productVariantId,
        int productId)
    {
        return await _dbSet
            .AsNoTracking()
            .Where(x =>
                x.IsActive &&
                (x.ProductVariantId == productVariantId ||
                 (x.ProductVariantId == null && x.ProductId == productId)))
            .OrderBy(x => x.ProductVariantId == productVariantId ? 0 : 1)
            .ThenBy(x => x.Quantity)
            .FirstOrDefaultAsync();
    }
}
