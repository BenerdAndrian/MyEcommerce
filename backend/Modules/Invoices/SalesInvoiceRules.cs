// Luật thuần của hóa đơn bán hàng (P6) — không I/O, unit test trực tiếp.

// Thời điểm lập hóa đơn (quyết định user §12.7): với hàng hóa là lúc chuyển giao quyền sở hữu cho người mua — mặc định
// khi giao thành công. Một chỗ duy nhất: kế toán tư vấn khác (vd. lúc thanh toán) → chỉ sửa ở đây.
public static class SalesInvoiceTimingRules
{
    // Delivered là điểm chính; CustomerReceived / Completed để bù khi sự kiện Delivered bị bỏ qua (đơn tới thẳng trạng thái sau)
    public static bool IsDue(OrderFulfillmentStatus status) =>
        status is OrderFulfillmentStatus.Delivered or OrderFulfillmentStatus.CustomerReceived or OrderFulfillmentStatus.Completed;
}

public sealed record SalesInvoiceLine(string Name, string? Sku, int Quantity, decimal Amount, bool IsGift);

public sealed record SalesInvoiceAmounts(decimal Total, decimal BeforeTax, decimal Tax);

public static class SalesInvoiceRules
{
    // Giá bán đã gồm VAT (giá niêm yết): trước thuế = tổng / (1 + thuế suất), thuế = tổng − trước thuế (cộng lại đúng tổng)
    public static SalesInvoiceAmounts SplitVat(decimal total, decimal vatRatePercent, int decimals)
    {
        if (vatRatePercent < 0)
            throw new ArgumentOutOfRangeException(nameof(vatRatePercent));
        var beforeTax = Math.Round(total / (1 + vatRatePercent / 100m), decimals, MidpointRounding.AwayFromZero);
        return new SalesInvoiceAmounts(total, beforeTax, total - beforeTax);
    }

    // Dòng hóa đơn = hàng khách thực trả (cùng công thức với hoàn tiền / tích điểm: OrderItemPricing) + add-on (dòng riêng, D9)
    // + 1 dòng phí giao hàng. Vật tư add-on (giấy gói…) không thành dòng riêng: đã nằm trong tiền add-on. Cần Include OrderItem.AddOns.
    public static List<SalesInvoiceLine> Lines(IEnumerable<es.OrderItem> items)
    {
        var list = items.Where(x => !x.IsAddOnMaterial).ToList();
        var lines = list.Select(x => new SalesInvoiceLine(
                x.ProductNameSnapshot ?? x.ProductVariants?.Product?.ProductName ?? $"Sản phẩm #{x.ProductVariantID}",
                x.SkuSnapshot ?? x.ProductVariants?.SKU,
                x.Quantity,
                OrderItemPricing.PaidProductAmount(x),
                x.IsGift))
            .ToList();
        lines.AddRange(list.SelectMany(x => x.AddOns).Select(a => new SalesInvoiceLine(
            a.ChoiceLabel == null ? a.Name : $"{a.Name} ({a.ChoiceLabel})", null, a.ChargeQuantity, OrderItemPricing.PaidAddOnAmount(a), false)));
        var shipping = list.Sum(OrderItemPricing.PaidShippingAmount);
        if (shipping > 0)
            lines.Add(new SalesInvoiceLine("Phí giao hàng", null, 1, shipping, false));
        return lines;
    }

    // Lùi dần 1, 2, 4… phút, tối đa 60 phút
    public static DateTime NextAttempt(DateTime now, int attempts) =>
        now.AddMinutes(Math.Min(60, Math.Pow(2, Math.Max(0, attempts - 1))));
}
