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

    public async Task<PackagingSpec?> GetByProductVariantIdAsync(
        int productVariantId)
    {
        return await _dbSet
            .FirstOrDefaultAsync(x =>
                x.ProductVariantId == productVariantId);
    }
}