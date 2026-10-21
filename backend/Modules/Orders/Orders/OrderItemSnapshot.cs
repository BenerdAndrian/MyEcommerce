using es;
using System.Text.Json;

// Snapshot mô tả hàng lúc đặt (s15e): tên sản phẩm, SKU, option đã chọn. Đơn cũ hiển thị đúng thứ khách đã mua dù sau đó
// admin đổi tên / SKU / option (O1 cho bỏ option, đổi tên value). Một nơi tạo + đọc; đơn trước s15e (snapshot null) đọc dữ liệu sống.
public static class OrderItemSnapshot
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static void Apply(OrderItem item, ProductVariants variant)
    {
        item.ProductNameSnapshot = variant.Product?.ProductName;
        item.SkuSnapshot = variant.SKU;
        item.OptionsSnapshotJson = JsonSerializer.Serialize(Options(variant), Json);
    }

    public static string ProductName(OrderItem item) =>
        item.ProductNameSnapshot ?? item.ProductVariants?.Product?.ProductName ?? "";

    public static string Sku(OrderItem item) =>
        item.SkuSnapshot ?? item.ProductVariants?.SKU ?? "";

    public static List<OptionValueResponseDto> OptionValues(OrderItem item) =>
        item.OptionsSnapshotJson is { } json
            ? JsonSerializer.Deserialize<List<OptionValueResponseDto>>(json, Json) ?? []
            : item.ProductVariants == null ? [] : Options(item.ProductVariants);

    private static List<OptionValueResponseDto> Options(ProductVariants variant) =>
        (variant.ProductVariantValues ?? [])
            .Where(x => x.OptionValue != null)
            .OrderBy(x => x.OptionValue.ProductOptions?.SortOrder ?? 0)
            .ThenBy(x => x.OptionValue.SortOrder)
            .Select(x => new OptionValueResponseDto
            {
                OptionValueID = x.OptionValueID,
                ProductOptionID = x.OptionValue.ProductOptionID,
                ProductOptionName = x.OptionValue.ProductOptions?.OptionName ?? "",
                Value = x.OptionValue.Value,
                SortOrder = x.OptionValue.SortOrder
            })
            .ToList();
}
