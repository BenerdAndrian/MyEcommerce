using ef;
using Microsoft.EntityFrameworkCore;

public class ProductVariantValueRepository : BaseRepository<ProductVariantValue>, IProductVariantValueRepository
{
    public ProductVariantValueRepository(StoreDbContext context) : base(context){}
    public async Task<List<ProductVariantValue>> GetByProductVariantIdAsync(int productVariantId)
    {
        return await _dbSet.Where(x=>x.ProductVariantID == productVariantId).ToListAsync();
    }
}