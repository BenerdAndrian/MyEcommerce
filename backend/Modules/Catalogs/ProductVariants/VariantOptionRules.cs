// Tổ hợp option của 1 variant (s15d): luật thuần, gọi khi tạo / sửa variant (ProductVariantService).
// - Sản phẩm không có option: đúng 1 variant mặc định (không chọn giá trị nào).
// - Sản phẩm có option: mỗi variant chọn đúng 1 giá trị cho MỖI option → khách chọn xong là ra đúng 1 variant.
// - Không 2 variant cùng tổ hợp. Thêm option cho sản phẩm đã có variant phải gán giá trị cho mọi variant hiện có
//   (ProductOptionService) nên variant mặc định không còn tồn tại song song với variant theo option (s15e O1, bỏ luật chặn).
// - Bỏ option chỉ khi các tổ hợp còn lại vẫn khác nhau (CanRemoveOption).
public static class VariantOptionRules
{
    public sealed record ExistingVariant(IReadOnlyCollection<int> OptionValueIds);

    public sealed record Violation(string Message, bool IsConflict);

    public const string DuplicateOptionMessage =
        "Một Variant không thể có nhiều Value của cùng một Option.";

    public static Violation? Check(
        IReadOnlyDictionary<int, string> productOptions,
        IReadOnlyCollection<(int OptionId, int ValueId)> chosen,
        IEnumerable<ExistingVariant> otherVariants)
    {
        if (chosen.GroupBy(x => x.OptionId).Any(g => g.Count() > 1))
            return new(DuplicateOptionMessage, false);

        var missing = productOptions
            .Where(o => chosen.All(c => c.OptionId != o.Key))
            .Select(o => o.Value)
            .ToList();

        if (missing.Count > 0)
            return new($"Variant phải chọn một giá trị cho mỗi tùy chọn của sản phẩm, còn thiếu: {string.Join(", ", missing)}.", false);

        var others = otherVariants.ToList();

        var values = chosen.Select(x => x.ValueId).ToHashSet();

        if (others.Any(x => values.SetEquals(x.OptionValueIds)))
            return new(chosen.Count == 0
                ? "Sản phẩm đã có biến thể mặc định."
                : "Đã có biến thể với tổ hợp giá trị này.", true);

        return null;
    }

    // Bỏ giá trị của 1 option khỏi mọi variant: các tổ hợp còn lại phải khác nhau (vd bỏ "Màu" khi có Đen/M và Trắng/M → trùng M)
    public static bool CanRemoveOption(
        IEnumerable<IReadOnlyCollection<int>> variantValueIds,
        IReadOnlySet<int> removedOptionValueIds)
    {
        var remaining = variantValueIds
            .Select(v => string.Join(",", v.Where(id => !removedOptionValueIds.Contains(id)).OrderBy(id => id)))
            .ToList();

        return remaining.Distinct().Count() == remaining.Count;
    }
}
