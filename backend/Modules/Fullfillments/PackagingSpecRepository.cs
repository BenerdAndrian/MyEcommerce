using ef;
using Microsoft.EntityFrameworkCore;

public class PackagingSpecRepository
    : BaseRepository<PackagingSpec>,
      IPackagingSpecRepository
{
    private readonly IAddOnPackagingScope _packagingScope;
    private readonly IAddOnPackagingSpecs _addOnPackaging;

    public PackagingSpecRepository(StoreDbContext context, IAddOnPackagingScope packagingScope, IAddOnPackagingSpecs addOnPackaging)
        : base(context)
    {
        _packagingScope = packagingScope;
        _addOnPackaging = addOnPackaging;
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
    // s15r: addOnIds/lineQuantity = add-on đóng gói của dòng (đóng gói đơn đã đặt); null = lấy theo phương án ship đang lập
    public async Task<PackagingSpec?> GetByProductVariantOrProductId(
        int productVariantId,
        int productId,
        IReadOnlyCollection<int>? addOnIds = null,
        int lineQuantity = 0)
    {
        // Sản phẩm của variant lấy từ DB, không tin caller: phân bổ kho giao hàng gửi ProductId = 0 → trước đây spec cấp
        // sản phẩm không bao giờ khớp ("chưa được cấu hình thông số đóng gói" dù sản phẩm đã có spec chung)
        productId = await _storeDbContext.Set<ProductVariants>()
            .Where(x => x.Id == productVariantId)
            .Select(x => (int?)x.ProductID)
            .FirstOrDefaultAsync() ?? productId;

        var normal = await GetNormalUnitSpecAsync(productVariantId, productId);

        var (scopeIds, scopeQuantity) = _packagingScope.For(productVariantId);
        var ids = addOnIds ?? scopeIds;
        return ids.Count == 0
            ? normal
            : await _addOnPackaging.ApplyAsync(productVariantId, productId, addOnIds != null ? lineQuantity : scopeQuantity, normal, ids);
    }

    private async Task<PackagingSpec?> GetNormalUnitSpecAsync(int productVariantId, int productId)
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
