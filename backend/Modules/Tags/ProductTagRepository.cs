using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class ProductTagRepository : BaseRepository<ProductTag>, IProductTagRepository
{
    public ProductTagRepository(StoreDbContext _context) : base(_context)
    {
    }
    public async Task<List<ProductTag>> GetAllTagsFromItemIds(List<int> productIds)
    {
        return await _dbSet.Include(x=>x.Product)
                           .Where(x=>productIds.Contains(x.ProductId)).ToListAsync();
    }
    public async Task<List<ProductTag>?> GetByProductId(int productId)
    {
        // Include Tag: trước s15e thiếu → GET api/products/{id}/tags trả phần tử null
        return await _dbSet.AsNoTracking().Include(x => x.Tag).Where(x=>x.ProductId == productId).ToListAsync();
    }

    public async Task<ProductTag?>GetProductTagAsync(int productId, int tagId)
    {
        return await _dbSet.FirstOrDefaultAsync(x=>x.ProductId == productId && x.TagId == tagId);
    }
}