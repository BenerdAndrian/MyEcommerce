using es;

// Snapshot số tiền khách thực trả theo từng OrderItem (policy 5.2 + 6), để hoàn tiền đúng phần đã trả:
//  - Tiền hàng: UnitPrice × Quantity − ProductDiscountAmount. ProductDiscountAmount = giảm giá cấp item
//    (PromotionEngine Items[]) + phần giảm giá cấp đơn phân bổ theo giá trị sau giảm cấp item.
//  - Phí ship: ShippingFeeAmount (phí gốc của item, đã chia theo shipment) − ShippingDiscountAmount
//    (reward ship cấp item) − OrderShippingDiscountAmount (freeship cấp đơn phân bổ).
// Mọi phân bổ dùng largest remainder ở đơn vị nhỏ nhất của tiền tệ: tổng các item = đúng tổng của đơn.
// Quà tặng / vật tư add-on (IsFreeLine): mọi khoản = 0 (không có giá trị hoàn).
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

        var original = lines.ToDictionary(x => x.ProductVariantID, x => x.UnitPrice * x.Quantity);

        var rawItem = lines.ToDictionary(
            x => x.ProductVariantID,
            x => Math.Min(
                original[x.ProductVariantID],
                Math.Max(0m, evaluation.Items
                    .Where(i => i.ProductVariantId == x.ProductVariantID)
                    .Sum(i => i.DiscountAmount))));

        // Giảm giá hàng thực tế không vượt tiền hàng (CheckoutPricing kẹp tổng >= 0)
        var total = Math.Min(Math.Max(0m, productDiscount), original.Values.Sum());

        // 1. Phần cấp item: tổng làm tròn, chia theo giảm thô của từng item
        var itemTotal = Math.Min(total, CurrencyPrecision.Round(rawItem.Values.Sum(), currency));
        var itemShares = AllocateCapped(
            itemTotal,
            lines.Select(x => (x.ProductVariantID, rawItem[x.ProductVariantID], original[x.ProductVariantID])).ToList(),
            currency);

        // 2. Phần cấp đơn (phần còn lại để khớp tổng đã làm tròn): chia theo giá trị sau giảm cấp item
        var orderTotal = total - itemShares.Values.Sum();
        var orderShares = AllocateCapped(
            orderTotal,
            lines.Select(x =>
            {
                var remaining = original[x.ProductVariantID] - itemShares[x.ProductVariantID];
                return (x.ProductVariantID, remaining, remaining);
            }).ToList(),
            currency);

        foreach (var line in lines)
        {
            line.OrderProductDiscountAmount = orderShares[line.ProductVariantID];
            line.ProductDiscountAmount = itemShares[line.ProductVariantID] + orderShares[line.ProductVariantID];
        }
    }

    // Phí ship của item lấy từ method đã chọn lúc đặt (đã chia theo shipment, decision 6)
    public static void ApplyShippingSnapshot(
        IReadOnlyCollection<OrderItem> items,
        IReadOnlyDictionary<int, ItemShippingMethodDto> selectedByVariant)
    {
        foreach (var item in items)
        {
            if (item.IsFreeLine || !selectedByVariant.TryGetValue(item.ProductVariantID, out var selected))
            {
                item.ShippingFeeAmount = 0m;
                item.ShippingDiscountAmount = 0m;
                item.OrderShippingDiscountAmount = 0m;
                continue;
            }

            item.ShippingFeeAmount = selected.TotalShippingFee;
            item.OrderShippingDiscountAmount = selected.OrderShippingDiscount;
            item.ShippingDiscountAmount = Math.Max(
                0m,
                selected.TotalShippingFee - selected.OrderShippingDiscount - selected.TotalPromotionAppliedShippingFee);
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

        // Khóa: dòng hàng = ProductVariantID (> 0), dòng add-on = số âm theo thứ tự (không trùng)
        var addOns = lines.SelectMany(x => x.AddOns).ToList();
        var shares = AllocateCapped(amount, lines.Select(x =>
            {
                var remaining = Math.Max(0m, x.UnitPrice * x.Quantity - x.ProductDiscountAmount);
                return (x.ProductVariantID, remaining, remaining);
            })
            .Concat(addOns.Select((a, i) => (-(i + 1), a.Amount, a.Amount)))
            .ToList(), currency);

        foreach (var line in lines)
            line.LoyaltyDiscountAmount = shares[line.ProductVariantID];
        for (var i = 0; i < addOns.Count; i++)
            addOns[i].LoyaltyDiscountAmount = shares[-(i + 1)];
    }

    // s15r: tiền khách thực trả cho một add-on
    public static decimal PaidAddOnAmount(OrderItemAddOn addOn) =>
        Math.Max(0m, addOn.Amount - addOn.LoyaltyDiscountAmount);

    // s15r phase 3: tiền add-on thực trả của dòng (tích điểm, hủy cả đơn) và phần hoàn được khi trả hàng (D7: trừ add-on
    // Admin đánh dấu không hoàn, vd đã khắc). Cần Include OrderItem.AddOns.
    public static decimal PaidAddOnsAmount(OrderItem item) =>
        item.AddOns.Sum(PaidAddOnAmount);

    public static decimal RefundableAddOnsAmount(OrderItem item) =>
        item.AddOns.Where(x => x.IsRefundable).Sum(PaidAddOnAmount);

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
