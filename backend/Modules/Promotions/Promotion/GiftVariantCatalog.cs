using ef;
using Microsoft.EntityFrameworkCore;

// Phiên bản có thể làm quà của các sản phẩm (đổi phiên bản khi hết hàng) + tồn bán được + tên / ảnh để hiện ở checkout.
// Được làm quà: phiên bản đang bán, hoặc mọi phiên bản của sản phẩm loại Quà tặng (hàng quà thường để "ngừng bán" trên cửa hàng);
// nguyên liệu không bao giờ. Tồn = ISellableStock (cùng nguồn với checkout / phân bổ).
public sealed record GiftVariantOption(int ProductVariantId, int ProductId, int Free, string ProductName, string? VariantLabel, string? ImageUrl);

public interface IGiftVariantCatalog
{
    Task<List<GiftVariantOption>> ForAsync(IReadOnlyCollection<int> productIds, IReadOnlyCollection<int> variantIds, CancellationToken ct = default);
}

public sealed class GiftVariantCatalog(StoreDbContext db, ISellableStock sellableStock) : IGiftVariantCatalog
{
    public async Task<List<GiftVariantOption>> ForAsync(
        IReadOnlyCollection<int> productIds, IReadOnlyCollection<int> variantIds, CancellationToken ct = default)
    {
        var products = productIds.Distinct().ToList();
        var variants = variantIds.Distinct().ToList();
        if (products.Count == 0 && variants.Count == 0)
            return [];

        var rows = await db.Set<ProductVariants>().AsNoTracking()
            .Where(x => products.Contains(x.ProductID) || variants.Contains(x.Id))
            .Where(x => x.Product.ProductType != ProductType.Ingredient)
            .Where(x => x.IsActive || x.Product.ProductType == ProductType.Gift || variants.Contains(x.Id))
            .Include(x => x.Product).ThenInclude(x => x.ProductImages)
            .Include(x => x.ProductImages)
            .Include(x => x.ProductVariantValues).ThenInclude(x => x.OptionValue).ThenInclude(x => x.ProductOptions)
            .AsSplitQuery()
            .ToListAsync(ct);

        var free = (await sellableStock.ForVariantsAsync(rows.Select(x => x.Id).ToList(), ct))
            .GroupBy(x => x.ProductVariantID)
            .ToDictionary(x => x.Key, x => x.Sum(s => Math.Max(0, s.Available)));

        return rows
            .Select(x => new GiftVariantOption(
                x.Id, x.ProductID, free.GetValueOrDefault(x.Id), x.Product.ProductName,
                VariantLabelRules.Label(x), ProductImageRules.PrimaryUrlForVariant(x)))
            .ToList();
    }
}
