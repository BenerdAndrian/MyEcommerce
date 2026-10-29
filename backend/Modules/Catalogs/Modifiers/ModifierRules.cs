// s15v F&B 1d (FB8): luật thuần của tùy chọn chế biến. Một dòng đơn = MỘT cấu hình đồng nhất (variant + lựa chọn + ghi chú): mọi phần
// của dòng làm giống nhau → lượng nguyên liệu mỗi phần đều, hủy / hoàn / trả từng dòng không cần tách. Cấu hình khác = dòng khác
// (vd. Trà sữa: 2 ly ít đá là một dòng, 1 ly không đá là dòng khác).
public sealed record ModifierOptionSnapshot(int Id, string Name, bool IsDefault, IReadOnlyList<(int IngredientVariantId, int Delta)> Ingredients);

// Chỉ lựa chọn đang bật của nhóm đang bật đã gắn vào sản phẩm
public sealed record ModifierGroupSnapshot(int Id, string Name, int MinSelect, int MaxSelect, IReadOnlyList<ModifierOptionSnapshot> Options);

public sealed record ResolvedModifierChoice(int OptionId, string GroupName, string OptionName, IReadOnlyList<(int IngredientVariantId, int Delta)> Ingredients);


public static class ModifierRules
{
    public const int MaxNameLength = 100;
    public const int MaxOptionsPerGroup = 50;
    public const int MaxSelectLimit = 20;
    public const int MaxGroupsPerProduct = 20;

    public sealed record OptionDraft(string Name, bool IsDefault, bool IsActive, IReadOnlyList<(int IngredientVariantId, int Delta)> Ingredients);

    // null = cấu hình nhóm hợp lệ
    public static string? ValidateGroup(string? name, int minSelect, int maxSelect, IReadOnlyList<OptionDraft> options)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > MaxNameLength)
            return $"Tên nhóm tùy chọn từ 1 đến {MaxNameLength} ký tự.";
        if (options.Count == 0 || options.Count > MaxOptionsPerGroup)
            return $"Nhóm tùy chọn có từ 1 đến {MaxOptionsPerGroup} lựa chọn.";
        if (options.Any(x => string.IsNullOrWhiteSpace(x.Name) || x.Name.Trim().Length > MaxNameLength))
            return $"Tên lựa chọn từ 1 đến {MaxNameLength} ký tự.";
        if (options.GroupBy(x => x.Name.Trim(), StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
            return "Tên lựa chọn trong một nhóm không được trùng.";
        var active = options.Where(x => x.IsActive).ToList();
        if (minSelect < 0 || maxSelect < 1 || maxSelect > MaxSelectLimit || minSelect > maxSelect || maxSelect > Math.Max(1, active.Count))
            return $"Số lựa chọn mỗi phần: tối thiểu 0..tối đa, tối đa 1..{MaxSelectLimit} và không quá số lựa chọn đang bật.";
        if (minSelect > active.Count)
            return "Nhóm bắt buộc cần đủ lựa chọn đang bật.";
        if (options.Any(x => x.IsDefault && !x.IsActive))
            return "Lựa chọn mặc định phải đang bật.";
        var defaults = active.Count(x => x.IsDefault);
        if (defaults > 0 && (defaults < minSelect || defaults > maxSelect))
            return "Số lựa chọn mặc định phải nằm trong khoảng tối thiểu–tối đa của nhóm.";
        foreach (var option in options)
        {
            if (option.Ingredients.GroupBy(x => x.IngredientVariantId).Any(g => g.Count() > 1))
                return "Mỗi nguyên liệu chỉ một dòng trong một lựa chọn.";
            if (option.Ingredients.Any(x => x.IngredientVariantId <= 0 || x.Delta == 0 || Math.Abs(x.Delta) > OrderLineStockRules.MaxRecipeQuantity))
                return "Lượng chỉnh nguyên liệu phải khác 0 và trong giới hạn định lượng.";
        }
        return null;
    }

    // Lựa chọn của một dòng (mọi phần như nhau): chỉ cần gửi lựa chọn khác mặc định — nhóm không gửi gì → mặc định của nhóm; kiểm
    // min–max từng nhóm; nhóm bắt buộc không có mặc định mà không chọn → 400. Kết quả theo thứ tự nhóm của sản phẩm.
    public static List<ResolvedModifierChoice> Resolve(IReadOnlyList<ModifierGroupSnapshot> groups, IReadOnlyList<int>? optionIds)
    {
        var ids = optionIds ?? [];
        if (groups.Count == 0)
            return ids.Count == 0 ? [] : throw new BadRequestException("Sản phẩm không có tùy chọn chế biến.");
        if (ids.Distinct().Count() != ids.Count)
            throw new BadRequestException("Một lựa chọn chỉ chọn một lần trên một dòng.");
        var known = groups.SelectMany(g => g.Options).Select(o => o.Id).ToHashSet();
        if (ids.Any(x => !known.Contains(x)))
            throw new BadRequestException($"Lựa chọn {ids.First(x => !known.Contains(x))} không dùng cho sản phẩm này hoặc đã tắt.");
        var choices = new List<ResolvedModifierChoice>();
        foreach (var group in groups)
        {
            var picked = group.Options.Where(o => ids.Contains(o.Id)).ToList();
            if (picked.Count == 0)
                picked = group.Options.Where(o => o.IsDefault).ToList();
            if (picked.Count == 0 && group.MinSelect > 0)
                throw new BadRequestException($"Nhóm \"{group.Name}\" bắt buộc: chọn một lựa chọn.");
            if (picked.Count < group.MinSelect || picked.Count > group.MaxSelect)
                throw new BadRequestException($"Nhóm \"{group.Name}\": chọn từ {group.MinSelect} đến {group.MaxSelect} lựa chọn.");
            choices.AddRange(picked.Select(o => new ResolvedModifierChoice(o.Id, group.Name, o.Name, o.Ingredients)));
        }
        return choices;
    }

    // Khóa cấu hình: hai dòng cùng variant + cùng lựa chọn (+ cùng ghi chú, caller) gộp làm một
    public static string Key(IEnumerable<ResolvedModifierChoice> choices) => string.Join(",", choices.Select(x => x.OptionId).OrderBy(x => x));

    // Nguyên liệu cả dòng món: (định lượng 1 phần ± chỉnh của các lựa chọn, kẹp ≥ 0) × số phần — đều mỗi phần nên giao / nhả một phần
    // vẫn chia hết (OrderLineStockRules.Portion). ⚙️ checked: không tràn số.
    public static List<(int IngredientVariantId, int Quantity)> LineIngredients(IReadOnlyList<RecipeComponent> recipe, int quantity,
        IReadOnlyList<ResolvedModifierChoice> choices)
    {
        var unit = OrderLineStockRules.Ingredients(recipe, 1).ToDictionary(x => x.IngredientVariantId, x => x.Quantity);
        foreach (var (id, delta) in choices.SelectMany(x => x.Ingredients))
            unit[id] = checked(unit.GetValueOrDefault(id) + delta);
        return unit.Where(x => x.Value > 0).OrderBy(x => x.Key).Select(x => (x.Key, checked(x.Value * quantity))).ToList();
    }

    // Dòng in trên hóa đơn / phiếu bếp: "Đá: Ít đá"
    public static string Label(string groupName, string optionName) => $"{groupName}: {optionName}";
}
