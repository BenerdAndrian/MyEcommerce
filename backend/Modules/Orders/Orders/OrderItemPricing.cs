using es;

// Snapshot số tiền khách thực trả theo từng OrderItem (policy 5.2 + 6), để hoàn tiền đúng phần đã trả:
//  - Tiền hàng: UnitPrice × Quantity − ProductDiscountAmount. ProductDiscountAmount = giảm giá cấp item
//    (PromotionEngine Items[]) + phần giảm giá cấp đơn phân bổ theo giá trị sau giảm cấp item.
//  - Phí ship: ShippingFeeAmount (phí gốc của item, đã chia theo shipment) − ShippingDiscountAmount
//    (reward ship cấp item) − OrderShippingDiscountAmount (freeship cấp đơn phân bổ).
// Mọi phân bổ dùng largest remainder ở đơn vị nhỏ nhất của tiền tệ: tổng các item = đúng tổng của đơn.
// Quà tặng / vật tư add-on (IsFreeLine): mọi khoản = 0 (không có giá trị hoàn).
// s15v F&B 1d: một variant có thể có NHIỀU dòng (mỗi dòng = một cấu hình đồng nhất: tùy chọn chế biến / ghi chú khác nhau) → phân bổ theo
// dòng (khóa = vị trí dòng, thứ tự variant rồi thứ tự thêm); giảm cấp item của một variant chia cho các dòng của nó theo tiền hàng.
// Đơn một dòng / variant (online) cho kết quả như trước.
public static class OrderItemPricing
{
    public static void ApplyProductDiscounts(
        IReadOnlyCollection<OrderItem> items,
        PromotionEvaluationResultDto evaluation,
        decimal productDiscount,
        string currency)
    {
        var lines = items.Where(x => !x.IsFreeLine).OrderBy(x => x.ProductVariantID).ToList();

        foreach (var gift in items.Where(x => x.IsFreeLine))
        {
            gift.ProductDiscountAmount = 0m;
            gift.OrderProductDiscountAmount = 0m;
        }

        if (lines.Count == 0)
            return;

        var original = lines.Select(x => x.UnitPrice * x.Quantity).ToList();
        var variantValue = lines.Select((x, i) => (x.ProductVariantID, Value: original[i]))
            .GroupBy(x => x.ProductVariantID).ToDictionary(g => g.Key, g => g.Sum(x => x.Value));
        var variantDiscount = evaluation.Items.GroupBy(i => i.ProductVariantId).ToDictionary(g => g.Key, g => Math.Max(0m, g.Sum(i => i.DiscountAmount)));

        // Giảm thô của dòng = giảm của variant × phần tiền hàng của dòng trong variant (chưa làm tròn: chỉ là trọng số)
        var rawItem = lines.Select((x, i) =>
        {
            var value = variantValue[x.ProductVariantID];
            var share = value == 0m ? 0m : variantDiscount.GetValueOrDefault(x.ProductVariantID) * original[i] / value;
            return Math.Min(original[i], share);
        }).ToList();

        // Giảm giá hàng thực tế không vượt tiền hàng (CheckoutPricing kẹp tổng >= 0)
        var total = Math.Min(Math.Max(0m, productDiscount), original.Sum());

        // 1. Phần cấp item: tổng làm tròn, chia theo giảm thô của từng dòng
        var itemTotal = Math.Min(total, CurrencyPrecision.Round(rawItem.Sum(), currency));
        var itemShares = AllocateCapped(itemTotal, lines.Select((_, i) => (i, rawItem[i], original[i])).ToList(), currency);

        // 2. Phần cấp đơn (phần còn lại để khớp tổng đã làm tròn): chia theo giá trị sau giảm cấp item
        var orderTotal = total - itemShares.Values.Sum();
        var orderShares = AllocateCapped(
            orderTotal,
            lines.Select((_, i) =>
            {
                var remaining = original[i] - itemShares[i];
                return (i, remaining, remaining);
            }).ToList(),
            currency);

        for (var i = 0; i < lines.Count; i++)
        {
            lines[i].OrderProductDiscountAmount = orderShares[i];
            lines[i].ProductDiscountAmount = itemShares[i] + orderShares[i];
        }
    }

    // Phí ship của item lấy từ method đã chọn lúc đặt (đã chia theo shipment, decision 6)
    // s15v 1d-online: phí ship chọn theo variant; một variant nhiều dòng (cấu hình khác nhau) → chia cho các dòng theo số lượng
    // (largest remainder, tổng các dòng = phí của variant). Một dòng / variant như trước.
    public static void ApplyShippingSnapshot(
        IReadOnlyCollection<OrderItem> items,
        IReadOnlyDictionary<int, ItemShippingMethodDto> selectedByVariant,
        string currency = "VND")
    {
        foreach (var item in items.Where(x => x.IsFreeLine || !selectedByVariant.ContainsKey(x.ProductVariantID)))
        {
            item.ShippingFeeAmount = 0m;
            item.ShippingDiscountAmount = 0m;
            item.OrderShippingDiscountAmount = 0m;
        }

        foreach (var group in items.Where(x => !x.IsFreeLine && selectedByVariant.ContainsKey(x.ProductVariantID)).GroupBy(x => x.ProductVariantID))
        {
            var selected = selectedByVariant[group.Key];
            var lines = group.ToList();
            var discount = Math.Max(0m, selected.TotalShippingFee - selected.OrderShippingDiscount - selected.TotalPromotionAppliedShippingFee);
            Dictionary<int, decimal> Split(decimal amount) => lines.Count == 1
                ? new Dictionary<int, decimal> { [0] = amount }
                : MoneyAllocator.Allocate(amount, lines.Select((x, i) => (i, (decimal)x.Quantity)).ToList(), currency);
            var (fees, orderDiscounts, discounts) = (Split(selected.TotalShippingFee), Split(selected.OrderShippingDiscount), Split(discount));
            for (var i = 0; i < lines.Count; i++)
                (lines[i].ShippingFeeAmount, lines[i].OrderShippingDiscountAmount, lines[i].ShippingDiscountAmount) = (fees[i], orderDiscounts[i], discounts[i]);
        }
    }

    // s15q: giảm bằng điểm (cấp đơn) chia cho các dòng theo tiền hàng còn lại sau khuyến mại (largest remainder):
    // hoàn tiền / tích điểm / hóa đơn theo tiền khách thực trả, điểm không bao giờ đổi thành tiền mặt.
    // s15r: add-on cũng trả được bằng điểm (D6) → mỗi dòng add-on nhận phần riêng theo tiền add-on (cần Include OrderItem.AddOns).
    public static void ApplyLoyaltyDiscount(IReadOnlyCollection<OrderItem> items, decimal amount, string currency)
    {
        foreach (var item in items)
        {
            item.LoyaltyDiscountAmount = 0m;
            foreach (var addOn in item.AddOns)
                addOn.LoyaltyDiscountAmount = 0m;
        }

        var lines = items.Where(x => !x.IsFreeLine).OrderBy(x => x.ProductVariantID).ToList();
        if (lines.Count == 0 || amount <= 0)
            return;

        // Khóa: dòng hàng = vị trí dòng (≥ 0), dòng add-on = số âm theo thứ tự (không trùng)
        var addOns = lines.SelectMany(x => x.AddOns).ToList();
        var shares = AllocateCapped(amount, lines.Select((x, i) =>
            {
                var remaining = Math.Max(0m, x.UnitPrice * x.Quantity - x.ProductDiscountAmount);
                return (i, remaining, remaining);
            })
            .Concat(addOns.Select((a, i) => (-(i + 1), a.Amount, a.Amount)))
            .ToList(), currency);

        for (var i = 0; i < lines.Count; i++)
            lines[i].LoyaltyDiscountAmount = shares[i];
        for (var i = 0; i < addOns.Count; i++)
            addOns[i].LoyaltyDiscountAmount = shares[-(i + 1)];
    }

    // s15v phụ phí tại cửa hàng: chia phụ phí ngày lễ + phí phục vụ thêm cho các dòng có tiền theo tiền hàng sau giảm + add-on của dòng
    // (cùng cơ sở với phụ phí); quà / vật tư = 0. Cơ sở toàn 0 mà vẫn có phí → chia đều theo dòng
    public static void ApplySurcharges(IReadOnlyCollection<OrderItem> items, decimal holiday, decimal extraService, string currency)
    {
        foreach (var item in items)
            (item.HolidaySurchargeAmount, item.ServiceChargeAmount) = (0m, 0m);
        var lines = items.Where(x => !x.IsFreeLine).OrderBy(x => x.ProductVariantID).ToList();
        if (lines.Count == 0)
            return;
        var weights = lines.Select((x, i) => (Key: i, Weight: Math.Max(0m, x.UnitPrice * x.Quantity - x.ProductDiscountAmount) + x.AddOns.Sum(a => a.Amount)))
            .ToList();
        if (weights.All(x => x.Weight == 0m))
            weights = weights.Select(x => (x.Key, Weight: 1m)).ToList();
        if (holiday > 0)
            foreach (var (key, share) in MoneyAllocator.Allocate(holiday, weights, currency))
                lines[key].HolidaySurchargeAmount = share;
        if (extraService > 0)
            foreach (var (key, share) in MoneyAllocator.Allocate(extraService, weights, currency))
                lines[key].ServiceChargeAmount = share;
    }

    // COD (design/cod.md §5): phí thu hộ khách trả chia cho các dòng có tiền theo tiền hàng sau giảm + add-on (như phụ phí tại quầy);
    // quà / vật tư = 0. Mỗi kiện thu cả phần phí của dòng trong kiện (CodAmounts); không thuộc tiền hoàn khi trả hàng.
    public static void ApplyCodFee(IEnumerable<OrderItem> items, decimal fee, string currency)
    {
        var all = items.ToList();
        foreach (var item in all)
            item.CodFeeAmount = 0m;
        var lines = all.Where(x => !x.IsFreeLine).OrderBy(x => x.ProductVariantID).ToList();
        if (fee <= 0m || lines.Count == 0)
            return;
        var weights = lines.Select((x, i) => (Key: i, Weight: Math.Max(0m, x.UnitPrice * x.Quantity - x.ProductDiscountAmount) + x.AddOns.Sum(a => a.Amount)))
            .ToList();
        if (weights.All(x => x.Weight == 0m))
            weights = weights.Select(x => (x.Key, Weight: 1m)).ToList();
        foreach (var (key, share) in MoneyAllocator.Allocate(fee, weights, currency))
            lines[key].CodFeeAmount = share;
    }

    // s15r: tiền khách thực trả cho một add-on
    public static decimal PaidAddOnAmount(OrderItemAddOn addOn) =>
        Math.Max(0m, addOn.Amount - addOn.LoyaltyDiscountAmount);

    // s15r phase 3: tiền add-on thực trả của dòng (tích điểm, hủy cả đơn). Cần Include OrderItem.AddOns.
    // (s15t: hoàn add-on khi đổi / trả do Admin quyết định — AddOnRefundRules, không tự tính theo hàng trả)
    public static decimal PaidAddOnsAmount(OrderItem item) =>
        item.AddOns.Sum(PaidAddOnAmount);

    public static decimal PaidProductAmount(OrderItem item) =>
        Math.Max(0m, item.UnitPrice * item.Quantity - item.ProductDiscountAmount - item.LoyaltyDiscountAmount);

    public static decimal PaidShippingAmount(OrderItem item) =>
        Math.Max(0m, item.ShippingFeeAmount - item.ShippingDiscountAmount - item.OrderShippingDiscountAmount);

    // Phần của `units` đơn vị tiếp theo, sau `unitsAlreadyRefunded` đơn vị đã hoàn trước đó.
    // Lũy kế: phần của n đơn vị đầu = round(total × n / quantity), nên nhiều lần hoàn một phần
    // cộng lại luôn bằng đúng total khi hoàn hết, không lần nào vượt phần còn lại.
    public static decimal ShareForUnits(
        decimal total,
        int quantity,
        int unitsAlreadyRefunded,
        int units,
        string currency)
    {
        if (quantity <= 0 || units <= 0)
            return 0m;

        if (unitsAlreadyRefunded < 0 || unitsAlreadyRefunded + units > quantity)
            throw new BadRequestException("Số lượng hoàn vượt quá số lượng đã mua.");

        return Cumulative(total, quantity, unitsAlreadyRefunded + units, currency)
            - Cumulative(total, quantity, unitsAlreadyRefunded, currency);
    }

    private static decimal Cumulative(decimal total, int quantity, int units, string currency) =>
        units >= quantity
            ? total
            : CurrencyPrecision.Round(total * units / quantity, currency);

    // MoneyAllocator nhưng không phần nào vượt sức chứa; phần vượt chia lại cho phần còn chỗ.
    // Tổng không chia hết (vượt tổng sức chứa) thì bị cắt ở tổng sức chứa.
    internal static Dictionary<int, decimal> AllocateCapped(
        decimal amount,
        IReadOnlyList<(int Key, decimal Weight, decimal Capacity)> shares,
        string currency)
    {
        var result = shares.ToDictionary(x => x.Key, _ => 0m);
        var remaining = Math.Min(amount, shares.Sum(x => Math.Max(0m, x.Capacity)));

        for (var round = 0; remaining > 0m && round < shares.Count + 1; round++)
        {
            var open = shares
                .Where(x => result[x.Key] < x.Capacity)
                .Select(x => (x.Key, Weight: Math.Max(0m, x.Weight)))
                .ToList();

            if (open.Count == 0)
                break;

            var allocated = MoneyAllocator.Allocate(remaining, open, currency);
            remaining = 0m;

            foreach (var (key, _) in open)
            {
                var capacity = shares.First(x => x.Key == key).Capacity;
                var take = Math.Min(allocated[key], capacity - result[key]);
                result[key] += take;
                remaining += allocated[key] - take;
            }
        }

        return result;
    }
}
