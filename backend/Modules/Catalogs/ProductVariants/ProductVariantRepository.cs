using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class ProductVariantRepository
    : BaseRepository<ProductVariants>,
      IProductVariantRepository
{
    public ProductVariantRepository(StoreDbContext context)
       : base(context)
    {
    }
    public async Task<List<PromotionProductVariantData>> GetPromotionDataByVariantIds(
    List<int> variantIds)
{
    return await _dbSet
        .AsNoTracking()
        .Where(x => variantIds.Contains(x.Id))
        .Select(x => new PromotionProductVariantData
        {
            ProductVariantId = x.Id,
            ProductId = x.ProductID,
            CategoryId = x.Product.CategoryID,
            UnitPrice = x.Price,

            TagIds = x.Product.ProductTags
                .Select(pt => pt.TagId)
                .ToList()
        })
        .ToListAsync();
}
    public async Task<List<ProductVariants>> GetAllProductVariantByIdsAsync(List<int> ProductVariantIds)
    {
        return await _dbSet.Where(x => ProductVariantIds.Contains(x.Id)).ToListAsync();
    }

    public async Task<ProductVariants?> GetByIdWithValuesAsync(int id)
    {
        return await _dbSet
            .Include(x => x.ProductVariantValues)
                .ThenInclude(x => x.OptionValue)
            .FirstOrDefaultAsync(x =>
                x.Id == id);
    }

    public async Task<List<ProductVariants>> GetByProductIdAsync(
        int productId)
    {
        return await _dbSet
            .Where(x => x.ProductID == productId)
            .Include(x=>x.ProductVariantValues)
            .ThenInclude(x=>x.OptionValue)
            .ToListAsync();
    }

    public async Task<List<int>> GetNotExistedProductAsync(List<int> ids)
    {
        var existingIds = _dbSet
        .Where(x =>
          ids.Contains(x.Id))
         .Select(x => x.Id)
         .ToList();


        return ids.Except(existingIds).ToList();

    }

    public async Task<List<ProductVariants>>
        GetByProductIdWithValuesAsync(int productId)
    {
        return await _dbSet
            .Where(x => x.ProductID == productId)
            .Include(x => x.ProductVariantValues)
                .ThenInclude(x => x.OptionValue)
            .ToListAsync();
    }

    public async Task<bool> ExistsSkuAsync(int id, string sku)
    {
        //ktra có record nào đang dùng sku này ko
        return await _dbSet
            .AnyAsync(x => x.SKU == sku && x.Id != id);
    }
}