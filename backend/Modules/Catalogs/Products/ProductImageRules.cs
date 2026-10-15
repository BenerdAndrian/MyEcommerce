using ef;

// Ảnh của một variant (user, s13): ảnh riêng của variant (ProductVariantID = variant) trước, sau đó ảnh chung
// của sản phẩm (ProductVariantID = null). Trong mỗi nhóm: ảnh chính trước, rồi theo DisplayOrder.
// Cần Include variant.ProductImages và variant.Product.ProductImages.
public static class ProductImageRules
{
    public static IEnumerable<ProductImage> ForVariant(ProductVariants? variant)
    {
        if (variant == null)
            return [];

        var own = (variant.ProductImages ?? [])
            .OrderByDescending(x => x.IsPrimary)
            .ThenBy(x => x.DisplayOrder);

        var shared = (variant.Product?.ProductImages ?? [])
            .Where(x => x.ProductVariantID == null)
            .OrderByDescending(x => x.IsPrimary)
            .ThenBy(x => x.DisplayOrder);

        return own.Concat(shared);
    }

    public static string? PrimaryUrlForVariant(ProductVariants? variant) =>
        ForVariant(variant).FirstOrDefault()?.ImageUrl;
}
