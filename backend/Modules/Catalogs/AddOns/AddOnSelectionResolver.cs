using ef;
using es;
using Microsoft.EntityFrameworkCore;

// Add-on phase 2 (s15r): lựa chọn add-on khách gửi lên cho một dòng hàng
public class AddOnSelectionInput
{
    public int AddOnId { get; set; }
    public int? ChoiceId { get; set; }
    public string? Text { get; set; }

    // Khóa so trùng lựa chọn add-on của một dòng (gộp dòng trùng ở checkout / quầy)
    public static string Key(List<AddOnSelectionInput> selections) =>
        string.Join(";", selections.OrderBy(x => x.AddOnId).Select(x => $"{x.AddOnId}|{x.ChoiceId}|{x.Text?.Trim()}"));
}

// Add-on đã kiểm + tính tiền cho một dòng (lưu trong phiên checkout Redis, trả cho client, chép sang OrderItemAddOn)
public class CheckoutItemAddOn
{
    public int AddOnId { get; set; }
    public int? ChoiceId { get; set; }
    public string Name { get; set; } = "";
    public string? ChoiceLabel { get; set; }
    public string? Text { get; set; }
    public decimal UnitPrice { get; set; }
    public AddOnPricingBasis PricingBasis { get; set; }
    public int ChargeQuantity { get; set; }
    public decimal Amount { get; set; }
    public bool IsRefundable { get; set; }
    public bool IsPersonalised { get; set; }
    public int? MaterialVariantId { get; set; }
    public int MaterialQuantity { get; set; }
    // s15r: add-on đổi quy cách đóng gói → báo giá ship tính theo AddOnPackagingRules
    public AddOnPackagingEffect PackagingEffect { get; set; }
}

// Một chỗ kiểm + tính add-on của một dòng cho giỏ, checkout và đặt hàng: add-on còn bật và áp cho sản phẩm (riêng sản phẩm,
// hoặc của danh mục mà sản phẩm không tắt), lựa chọn / chữ hợp lệ (ProductAddOnRules.ValidateSelection), không chọn trùng,
// vật tư đủ tồn (tổng các kho; đặt hàng kiểm lại theo đúng kho giao). Sai → 400 tiếng Việt.
public interface IAddOnSelectionResolver
{
    Task<List<CheckoutItemAddOn>> ResolveAsync(int productId, int quantity, IReadOnlyCollection<AddOnSelectionInput> selections,
        CancellationToken ct = default);
}

public class AddOnSelectionResolver(StoreDbContext db) : IAddOnSelectionResolver
{
    public async Task<List<CheckoutItemAddOn>> ResolveAsync(int productId, int quantity, IReadOnlyCollection<AddOnSelectionInput> selections,
        CancellationToken ct = default)
    {
        if (selections == null || selections.Count == 0)
            return [];

        if (selections.GroupBy(x => x.AddOnId).Any(g => g.Count() > 1))
            throw new BadRequestException("Mỗi add-on chỉ được chọn một lần cho một dòng hàng.");

        var categoryId = await db.Set<Product>().AsNoTracking()
            .Where(x => x.Id == productId).Select(x => (int?)x.CategoryID).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Không tìm thấy sản phẩm.");

        var ids = selections.Select(x => x.AddOnId).ToList();
        var excluded = db.Set<ProductAddOnExclusion>().Where(x => x.ProductId == productId).Select(x => x.AddOnId);
        var addOns = await db.Set<ProductAddOn>().AsNoTracking()
            .Include(x => x.Choices)
            .Where(x => ids.Contains(x.Id) && x.IsActive)
            .Where(x => x.ProductId == productId || (x.CategoryId == categoryId && !excluded.Contains(x.Id)))
            .ToDictionaryAsync(x => x.Id, ct);

        var result = new List<CheckoutItemAddOn>();
        foreach (var selection in selections)
        {
            if (!addOns.TryGetValue(selection.AddOnId, out var addOn))
                throw new BadRequestException($"Add-on {selection.AddOnId} không áp dụng cho sản phẩm này hoặc đã ngừng.");

            var choice = selection.ChoiceId is { } choiceId ? addOn.Choices.FirstOrDefault(c => c.Id == choiceId) : null;
            var text = string.IsNullOrWhiteSpace(selection.Text) ? null : selection.Text.Trim();

            var error = ProductAddOnRules.ValidateSelection(addOn.InputType, addOn.MaxTextLength, selection.ChoiceId, choice?.IsActive, text);
            if (error != null)
                throw new BadRequestException($"{addOn.Name}: {error}");

            var unitPrice = choice?.Price ?? addOn.Price;
            result.Add(new CheckoutItemAddOn
            {
                AddOnId = addOn.Id,
                ChoiceId = choice?.Id,
                Name = addOn.Name,
                ChoiceLabel = choice?.Label,
                Text = text,
                UnitPrice = unitPrice,
                PricingBasis = addOn.PricingBasis,
                ChargeQuantity = ProductAddOnRules.ChargeQuantity(addOn.PricingBasis, quantity),
                Amount = ProductAddOnRules.Amount(unitPrice, addOn.PricingBasis, quantity),
                IsRefundable = addOn.IsRefundable,
                IsPersonalised = addOn.IsPersonalised,
                MaterialVariantId = addOn.MaterialVariantId,
                MaterialQuantity = ProductAddOnRules.MaterialNeeded(addOn.MaterialVariantId, addOn.MaterialQuantity, addOn.PricingBasis, quantity),
                PackagingEffect = addOn.PackagingEffect
            });
        }

        if (AddOnPackagingRules.ValidateSelection(result.Select(x => x.PackagingEffect)) is { } packagingError)
            throw new BadRequestException(packagingError);

        await EnsureMaterialStockAsync(result, ct);
        return result;
    }

    // Vật tư (cộng nhu cầu của các add-on dùng cùng vật tư) phải đủ tồn khả dụng ở các kho
    private async Task EnsureMaterialStockAsync(List<CheckoutItemAddOn> addOns, CancellationToken ct)
    {
        var needs = addOns.Where(x => x.MaterialVariantId != null)
            .GroupBy(x => x.MaterialVariantId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.MaterialQuantity));
        if (needs.Count == 0)
            return;

        var ids = needs.Keys.ToList();
        var available = await db.Set<Stock>().AsNoTracking()
            .Where(x => ids.Contains(x.ProductVariantID))
            .GroupBy(x => x.ProductVariantID)
            .Select(g => new { g.Key, Available = g.Sum(x => x.OnHand - x.ReservedQuantity) })
            .ToDictionaryAsync(x => x.Key, x => x.Available, ct);

        var shortage = addOns.FirstOrDefault(x => x.MaterialVariantId is { } m && available.GetValueOrDefault(m) < needs[m]);
        if (shortage != null)
            throw new BadRequestException($"{shortage.Name}: đã hết vật tư, vui lòng bỏ chọn hoặc giảm số lượng.");
    }
}
