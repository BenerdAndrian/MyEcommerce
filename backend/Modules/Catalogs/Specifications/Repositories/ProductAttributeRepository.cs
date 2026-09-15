using ef;
using Microsoft.EntityFrameworkCore;

public class ProductAttributeRepository
    : BaseRepository<ProductAttribute>,
      IProductAttributeRepository
{
    public ProductAttributeRepository(
        StoreDbContext context)
        : base(context)
    {
    }

    public async Task<List<ProductAttribute>>
        GetByProductIdAsync(int productId)
    {
        return await _dbSet
            .AsNoTracking()
            .Include(x => x.Attribute)
            .Where(x => x.ProductId == productId)
            .ToListAsync();
    }

    public async Task<ProductAttribute?>
        GetByIdWithAttributeAsync(
            int productId,
            int id)
    {
        return await _dbSet
            .Include(x => x.Attribute)
            .FirstOrDefaultAsync(x =>
                x.Id == id &&
                x.ProductId == productId);
    }

    public async Task<bool> ExistsAsync(
        int productId,
        int attributeId)
    {
        return await _dbSet.AnyAsync(x =>
            x.ProductId == productId &&
            x.AttributeId == attributeId);
    }
}