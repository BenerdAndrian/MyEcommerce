// Luật thuần của phần thưởng tặng quà (user 2026-11-05) — một chỗ cho engine, checkout, đặt đơn, POS:
// - bao nhiêu quà: số lượng quà × bội số điều kiện khi bật "lặp theo bội số" (mua 5 tặng 1 → mua 10 tặng 2, mua 12 vẫn 2);
// - quà "cùng phiên bản khách mua" chia cho các phiên bản đã mua theo số lượng (phần dư lớn nhất);
// - chọn phiên bản quà còn hàng: phiên bản ưu tiên nếu đủ, không thì phiên bản khác của cùng sản phẩm còn nhiều nhất,
//   không còn → không tặng (null).
public static class GiftRewardRules
{
    // Reward quà có đủ dữ liệu để tặng theo kiểu của nó
    public static bool HasGiftSource(GiftMode mode, int? productId, int? productVariantId) => mode switch
    {
        GiftMode.FixedVariant => productId.HasValue && productVariantId.HasValue,
        GiftMode.AnyVariantOfProduct => productId.HasValue,
        GiftMode.SamePurchasedVariant => true,
        _ => false
    };

    // Bội số điều kiện: nhỏ nhất trong các điều kiện "≥ / >" về số lượng / số tiền / tổng đơn đã thỏa; không có điều kiện
    // kiểu đó (vd. chỉ hạng thành viên) → 1. "> N" số lượng = "≥ N + 1" (số nguyên); số tiền giữ nguyên ngưỡng.
    public static int Multiple(IEnumerable<(PromotionRuleType Type, PromotionOperator Operator, decimal Threshold, decimal? Actual)> rules)
    {
        int? multiple = null;
        foreach (var rule in rules)
        {
            if (rule.Type is not (PromotionRuleType.Quantity or PromotionRuleType.Amount or PromotionRuleType.OrderSubTotal))
                continue;
            if (rule.Operator is not (PromotionOperator.GreaterThan or PromotionOperator.GreaterThanOrEqual) || rule.Actual is null)
                continue;
            var threshold = rule.Type == PromotionRuleType.Quantity && rule.Operator == PromotionOperator.GreaterThan
                ? rule.Threshold + 1
                : rule.Threshold;
            if (threshold <= 0)
                continue;
            var times = (int)Math.Floor(rule.Actual.Value / threshold);
            multiple = multiple is null ? times : Math.Min(multiple.Value, times);
        }
        return Math.Max(1, multiple ?? 1);
    }

    public static int TotalQuantity(Reward gift, int multiple) =>
        Math.Max(0, gift.Quantity) * (gift.RepeatPerMultiple ? Math.Max(1, multiple) : 1);

    // Chia `total` quà cho các dòng theo số lượng mua (phương pháp phần dư lớn nhất; hòa → dòng đứng trước). Dòng 0 quà bị bỏ.
    public static List<(int VariantId, int Quantity)> Distribute(int total, IReadOnlyList<(int VariantId, int Quantity)> lines)
    {
        var sum = lines.Sum(x => Math.Max(0, x.Quantity));
        if (total <= 0 || sum == 0)
            return [];

        var shares = lines
            .Select((line, index) =>
            {
                var exact = (decimal)total * Math.Max(0, line.Quantity) / sum;
                return (line.VariantId, Index: index, Whole: (int)Math.Floor(exact), Remainder: exact - Math.Floor(exact));
            })
            .ToList();
        var left = total - shares.Sum(x => x.Whole);
        var bonus = shares.OrderByDescending(x => x.Remainder).ThenBy(x => x.Index).Take(left).Select(x => x.Index).ToHashSet();

        return shares
            .Select(x => (x.VariantId, Quantity: x.Whole + (bonus.Contains(x.Index) ? 1 : 0)))
            .Where(x => x.Quantity > 0)
            .ToList();
    }

    // Phiên bản quà: `preferred` nếu còn đủ; cho phép đổi → phiên bản còn nhiều nhất trong `candidates` (hòa → id nhỏ);
    // `free` = còn bán được SAU khi trừ hàng khách mua + quà đã chọn trước. Không đủ → null (không tặng).
    public static int? ChooseVariant(int? preferred, bool allowSubstitute, IReadOnlyDictionary<int, int> free, int quantity)
    {
        if (quantity <= 0)
            return null;
        if (preferred is int wanted && free.GetValueOrDefault(wanted) >= quantity)
            return wanted;
        if (!allowSubstitute)
            return null;
        return free
            .Where(x => x.Value >= quantity && x.Key != preferred)
            .OrderByDescending(x => x.Value).ThenBy(x => x.Key)
            .Select(x => (int?)x.Key)
            .FirstOrDefault();
    }
}
