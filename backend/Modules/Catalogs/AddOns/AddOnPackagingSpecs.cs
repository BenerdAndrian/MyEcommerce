using ef;
using Microsoft.EntityFrameworkCore;

// Add-on đóng gói của các dòng trong phương án ship đang lập (một request): ShippingOptionService đặt khi bắt đầu lập phương án,
// các chỗ đọc quy cách đơn vị (variant.PackagingSpec, phân loại cồng kềnh) áp theo đó. Rỗng = quy cách thường.
public interface IAddOnPackagingScope
{
    void Set(IEnumerable<OrderItemDto> items);
    (IReadOnlyCollection<int> AddOnIds, int Quantity) For(int productVariantId);
}

public class AddOnPackagingScope : IAddOnPackagingScope
{
    private Dictionary<int, (IReadOnlyCollection<int>, int)> _lines = [];

    public void Set(IEnumerable<OrderItemDto> items) =>
        _lines = items
            .Where(x => x.PackagingAddOnIds is { Count: > 0 })
            .GroupBy(x => x.ProductVariantId)
            .ToDictionary(g => g.Key, g => ((IReadOnlyCollection<int>)g.First().PackagingAddOnIds, g.Sum(x => x.Quantity)));

    public (IReadOnlyCollection<int> AddOnIds, int Quantity) For(int productVariantId) =>
        _lines.TryGetValue(productVariantId, out var line) ? line : ([], 0);
}

// Tính quy cách 1 đơn vị có add-on (AddOnPackagingRules.Resolve) từ quy cách thường + add-on + bản ghi đè trong DB.
// Một chỗ cho: variant.PackagingSpec trong phương án ship, phân loại cồng kềnh, tính lại kiện khi đóng gói.
public interface IAddOnPackagingSpecs
{
    Task<PackagingSpec?> ApplyAsync(int productVariantId, int productId, int quantity, PackagingSpec? normal, IReadOnlyCollection<int> addOnIds);
}

public class AddOnPackagingSpecs(StoreDbContext db) : IAddOnPackagingSpecs
{
    public async Task<PackagingSpec?> ApplyAsync(int productVariantId, int productId, int quantity, PackagingSpec? normal, IReadOnlyCollection<int> addOnIds)
    {
        if (addOnIds.Count == 0)
            return normal;

        // Đơn đã đặt vẫn đóng gói theo add-on dù Admin tắt add-on sau đó (không lọc IsActive)
        var addOns = await db.Set<ProductAddOn>().AsNoTracking()
            .Where(x => addOnIds.Contains(x.Id) && x.PackagingEffect != AddOnPackagingEffect.None)
            .ToListAsync();
        if (addOns.Count == 0)
            return normal;

        var ids = addOns.Select(x => x.Id).ToList();
        var overrides = await db.Set<AddOnPackagingOverride>().AsNoTracking()
            .Where(x => ids.Contains(x.AddOnId) && (x.ProductVariantId == productVariantId || x.ProductId == productId))
            .ToListAsync();

        return AddOnPackagingRules.Resolve(normal, quantity, addOns
            .Select(a => new AddOnPackagingRules.Selected(
                a.Id, a.PackagingEffect, a.PricingBasis,
                a.PackagingWeight, a.PackagingLength, a.PackagingWidth, a.PackagingHeight,
                // Bản ghi đè theo variant ưu tiên hơn theo sản phẩm
                overrides.FirstOrDefault(o => o.AddOnId == a.Id && o.ProductVariantId == productVariantId)
                    ?? overrides.FirstOrDefault(o => o.AddOnId == a.Id && o.ProductId == productId),
                a.MaxUnitsPerParcel))
            .ToList());
    }
}
