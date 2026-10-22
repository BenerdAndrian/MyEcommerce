using ef;
using es;
using Microsoft.EntityFrameworkCore;

public class ProductVariantRepository
    : BaseRepository<ProductVariants>,
      IProductVariantRepository
{
    private readonly StoreDbContext _context;

    public ProductVariantRepository(StoreDbContext context)
       : base(context)
    {
        _context = context;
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
        // Checkout/đặt hàng/ước tính parcel đọc Product, ảnh, option value và packaging spec
        var variants = await _dbSet
            .Include(x => x.Product)
                .ThenInclude(x => x.ProductTags)
            .Include(x => x.Product)
                .ThenInclude(x => x.ProductImages)   // ảnh chung của sản phẩm (ProductImageRules)
            .Include(x => x.ProductImages)
            .Include(x => x.ProductVariantValues)
                .ThenInclude(x => x.OptionValue)
                    .ThenInclude(x => x.ProductOptions)
            .Where(x => ProductVariantIds.Contains(x.Id))
            .AsSplitQuery()
            .ToListAsync();

        await FillUnitPackagingSpecsAsync(variants);

        return variants;
    }

    // ProductVariants.PackagingSpec không map EF (1 variant có nhiều spec theo Quantity):
    // gán spec đơn vị = spec riêng của variant, không có thì spec cấp product;
    // ưu tiên Quantity nhỏ nhất (cùng quy tắc PackagingSpecRepository.GetByProductVariantOrProductId)
    private async Task FillUnitPackagingSpecsAsync(List<ProductVariants> variants)
    {
        if (variants.Count == 0)
            return;

        var variantIds = variants.Select(x => x.Id).ToList();
        var productIds = variants.Select(x => x.ProductID).Distinct().ToList();

        var specs = await _context.Set<PackagingSpec>()
            .AsNoTracking()
            .Where(x =>
                x.IsActive &&
                ((x.ProductVariantId != null && variantIds.Contains(x.ProductVariantId.Value)) ||
                 (x.ProductVariantId == null && x.ProductId != null && productIds.Contains(x.ProductId.Value))))
            .ToListAsync();

        foreach (var variant in variants)
        {
            variant.PackagingSpec =
                specs
                    .Where(x => x.ProductVariantId == variant.Id)
                    .OrderBy(x => x.Quantity)
                    .FirstOrDefault()
                ?? specs
                    .Where(x => x.ProductVariantId == null && x.ProductId == variant.ProductID)
                    .OrderBy(x => x.Quantity)
                    .FirstOrDefault()!;
        }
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

    public async Task<(int VariantId, string MatchedBy)?> FindIdByCodeAsync(string code, CancellationToken cancellationToken = default)
    {
        if (await _dbSet.Where(x => x.Barcode == code).Select(x => (int?)x.Id).FirstOrDefaultAsync(cancellationToken) is { } byBarcode)
            return (byBarcode, "Barcode");
        if (await _context.Set<ProductVariantBarcode>().Where(x => x.Code == code).Select(x => (int?)x.ProductVariantId).FirstOrDefaultAsync(cancellationToken) is { } byExtra)
            return (byExtra, "ExtraBarcode");
        if (await _dbSet.Where(x => x.SKU == code).Select(x => (int?)x.Id).FirstOrDefaultAsync(cancellationToken) is { } bySku)
            return (bySku, "Sku");
        return null;
    }

    public async Task<ProductVariants?> GetForLookupAsync(int id, CancellationToken cancellationToken = default) =>
        await _dbSet.AsNoTracking()
            .Include(x => x.Product)
            .Include(x => x.ProductVariantValues).ThenInclude(x => x.OptionValue).ThenInclude(x => x.ProductOptions)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<bool> ExistsSkuAsync(int id, string sku)
    {
        //ktra có record nào đang dùng sku này ko
        return await _dbSet
            .AnyAsync(x => x.SKU == sku && x.Id != id);
    }

    // UPDATE … SET SoldQuantity = SoldQuantity + delta (sàn 0): cộng dồn trên giá trị hiện tại trong DB,
    // hai giao dịch đồng thời không ghi đè nhau (đọc-sửa-ghi trên entity sẽ mất một lượt)
    public async Task ChangeSoldQuantityAsync(int productVariantId, int delta)
    {
        await _dbSet
            .Where(x => x.Id == productVariantId)
            .ExecuteUpdateAsync(s => s.SetProperty(
                x => x.SoldQuantity,
                x => x.SoldQuantity + delta > 0 ? x.SoldQuantity + delta : 0));
    }
}