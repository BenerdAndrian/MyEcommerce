using ef;
using Microsoft.EntityFrameworkCore;

public class ProductVariantSpecificationRepository
    : BaseRepository<ProductVariantSpecification>,
      IProductVariantSpecificationRepository
{
    public ProductVariantSpecificationRepository(
        StoreDbContext context)
        : base(context)
    {
    }

    public async Task<List<ProductVariantSpecification>>
        GetByProductVariantIdAsync(int productVariantId)
    {
        return await _dbSet
            .AsNoTracking()
            .Include(x => x.Attribute)
            .Where(x => x.ProductVariantId == productVariantId)
            .ToListAsync();
    }

    public async Task<ProductVariantSpecification?>
        GetByIdWithSpecificationAsync(int id)
    {
        return await _dbSet
            .Include(x => x.Attribute)
            .FirstOrDefaultAsync(x => x.Id == id);
    }

    public async Task<bool> ExistsAsync(
        int productVariantId,
        int specificationId)
    {
        return await _dbSet.AnyAsync(x =>
            x.ProductVariantId == productVariantId &&
            x.AttributeId == specificationId);
    }
}