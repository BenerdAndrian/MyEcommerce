// Tên phiên bản để hiển thị cho nhân viên (màn tồn kho…): giá trị tùy chọn theo thứ tự nhóm tùy chọn, vd. "Hải sản · Cấp 1".
// Không có tùy chọn (sản phẩm một phiên bản) → null (màn hình hiện SKU). Cùng quy tắc với variantLabel của frontend.
public static class VariantLabelRules
{
    public static string? Label(ProductVariants variant) =>
        Label((variant.ProductVariantValues ?? [])
            .Where(x => x.OptionValue != null)
            .Select(x => (x.OptionValue.ProductOptions?.SortOrder ?? 0, x.OptionValue.Value)));

    public static string? Label(IEnumerable<(int OptionSortOrder, string Value)> values)
    {
        var ordered = values.OrderBy(x => x.OptionSortOrder).Select(x => x.Value.Trim()).Where(x => x.Length > 0).ToList();
        return ordered.Count == 0 ? null : string.Join(" · ", ordered);
    }
}
