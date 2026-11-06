// Luật thuần của hóa đơn bán hàng (P6) — không I/O, unit test trực tiếp.

// Thời điểm lập hóa đơn (quyết định user §12.7): với hàng hóa là lúc chuyển giao quyền sở hữu cho người mua — mặc định
// khi giao thành công. Một chỗ duy nhất: kế toán tư vấn khác (vd. lúc thanh toán) → chỉ sửa ở đây.
public static class SalesInvoiceTimingRules
{
    // Delivered là điểm chính; CustomerReceived / Completed để bù khi sự kiện Delivered bị bỏ qua (đơn tới thẳng trạng thái sau)
    public static bool IsDue(OrderFulfillmentStatus status) =>
        status is OrderFulfillmentStatus.Delivered or OrderFulfillmentStatus.CustomerReceived or OrderFulfillmentStatus.Completed;
}

// E4: mỗi dòng mang thuế suất của nó (nhóm hàng) + tiền trước thuế / tiền thuế đã tách. Dòng cũ (trước E4) đọc ra = 0.
public sealed record SalesInvoiceLine(string Name, string? Sku, int Quantity, decimal Amount, bool IsGift,
    decimal VatRatePercent = 0, bool NotSubjectToVat = false, decimal AmountBeforeTax = 0, decimal TaxAmount = 0, string? TaxCode = null);

public sealed record SalesInvoiceAmounts(decimal Total, decimal BeforeTax, decimal Tax);

public static class SalesInvoiceRules
{
    public const string ShippingLineName = "Phí giao hàng";
    public const string HolidaySurchargeLineName = "Phụ phí ngày lễ";
    public const string ServiceChargeLineName = "Phí phục vụ thêm";
    // COD: phí thu hộ khách trả (design/cod.md §5)
    public const string CodFeeLineName = "Phí thu hộ";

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
    // E4: hàng theo nhóm thuế của sản phẩm / danh mục (rateOf), add-on và phí giao hàng theo thuế mặc định.
    public static List<SalesInvoiceLine> Lines(IEnumerable<es.OrderItem> items, Func<es.OrderItem, TaxRate> rateOf, TaxRate fallback, int decimals)
    {
        var list = items.Where(x => !x.IsAddOnMaterial).ToList();
        var lines = list.Select(x => Line(
                x.ProductNameSnapshot ?? x.ProductVariants?.Product?.ProductName ?? $"Sản phẩm #{x.ProductVariantID}",
                x.SkuSnapshot ?? x.ProductVariants?.SKU,
                x.Quantity,
                OrderItemPricing.PaidProductAmount(x),
                x.IsGift, rateOf(x), decimals))
            .ToList();
        lines.AddRange(list.SelectMany(x => x.AddOns).Select(a => Line(
            a.ChoiceLabel == null ? a.Name : $"{a.Name} ({a.ChoiceLabel})", null, a.ChargeQuantity, OrderItemPricing.PaidAddOnAmount(a), false, fallback, decimals)));
        var shipping = list.Sum(OrderItemPricing.PaidShippingAmount);
        if (shipping > 0)
            lines.Add(Line(ShippingLineName, null, 1, shipping, false, fallback, decimals));
        // s15v phụ phí tại cửa hàng: mỗi loại một dòng, thuế mặc định
        var holiday = list.Sum(x => x.HolidaySurchargeAmount);
        if (holiday > 0)
            lines.Add(Line(HolidaySurchargeLineName, null, 1, holiday, false, fallback, decimals));
        var service = list.Sum(x => x.ServiceChargeAmount);
        if (service > 0)
            lines.Add(Line(ServiceChargeLineName, null, 1, service, false, fallback, decimals));
        var codFee = list.Sum(x => x.CodFeeAmount);
        if (codFee > 0)
            lines.Add(Line(CodFeeLineName, null, 1, codFee, false, fallback, decimals));
        return lines;
    }

    // Tổng hóa đơn = cộng các dòng (mỗi dòng đã tách thuế theo thuế suất của nó)
    public static SalesInvoiceAmounts Totals(IReadOnlyCollection<SalesInvoiceLine> lines) =>
        new(lines.Sum(x => x.Amount), lines.Sum(x => x.AmountBeforeTax), lines.Sum(x => x.TaxAmount));

    // Một thuế suất chung khi mọi dòng cùng thuế (hiển thị); khác nhau → null (xem từng dòng)
    public static decimal? UniformRate(IReadOnlyCollection<SalesInvoiceLine> lines) =>
        lines.Select(x => x.VatRatePercent).Distinct().Count() == 1 ? lines.First().VatRatePercent : null;

    private static SalesInvoiceLine Line(string name, string? sku, int quantity, decimal amount, bool isGift, TaxRate rate, int decimals)
    {
        var split = SplitVat(amount, rate.RatePercent, decimals);
        return new SalesInvoiceLine(name, sku, quantity, amount, isGift, rate.RatePercent, rate.NotSubjectToVat, split.BeforeTax, split.Tax, rate.Code);
    }

    // Lùi dần 1, 2, 4… phút, tối đa 60 phút
    public static DateTime NextAttempt(DateTime now, int attempts) =>
        now.AddMinutes(Math.Min(60, Math.Pow(2, Math.Max(0, attempts - 1))));
}

// OF9 (2026-11-01, nguồn tổng hợp — kế toán đối chiếu văn bản gốc): hóa đơn khởi tạo từ máy tính tiền phải truyền dữ liệu cho cơ quan
// thuế trong ngày. Đơn bán offline đồng bộ sang ngày (theo giờ shop) khác ngày bán → vẫn phát hành với ngày bán, báo kế toán kiểm / giải trình.
public static class SalesInvoiceDateRules
{
    public static bool IssuedLate(InvoiceKind kind, DateTime? soldAtUtc, DateTime issuedAtUtc, TimeZoneInfo zone) =>
        kind == InvoiceKind.CashRegister && soldAtUtc is { } sold
        && DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(issuedAtUtc, DateTimeKind.Utc), zone))
           > DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(sold, DateTimeKind.Utc), zone));

    public static string LateNote(DateTime soldAtUtc, DateTime issuedAtUtc) =>
        $"Đơn bán offline lúc {soldAtUtc:yyyy-MM-dd HH:mm} UTC, phát hành lúc {issuedAtUtc:yyyy-MM-dd HH:mm} UTC (sang ngày khác): hóa đơn máy tính tiền phải truyền dữ liệu trong ngày — kế toán kiểm / giải trình.";
}
