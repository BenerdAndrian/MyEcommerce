// COD (design/cod.md, user duyệt 2026-11-06): luật thuần — được chọn COD không, và mỗi kiện thu bao nhiêu.
public sealed record CodDecision(bool Available, string? Reason)
{
    public static readonly CodDecision Yes = new(true, null);
    public static CodDecision No(string reason) => new(false, reason);
}

public static class CodEligibilityRules
{
    public const string MarketMessage = "Thanh toán khi nhận hàng (COD) chưa hỗ trợ cho địa chỉ giao này.";
    public const string ProviderMessage = "Có kiện đi hãng vận chuyển không thu hộ, đơn này cần thanh toán trước.";
    public const string RefusedMessage = "Tài khoản đã có đơn thanh toán khi nhận hàng bị hoàn vì không nhận hàng; vui lòng thanh toán trước.";
    private static readonly System.Globalization.CultureInfo VietnameseNumbers = System.Globalization.CultureInfo.GetCultureInfo("vi-VN");

    // Lý do không cho COD (null = cho). Thứ tự: thị trường → hãng của mọi kiện → hạn mức → số lần bom hàng.
    // maxAmount 0 = không giới hạn; refusalLimit 0 = không chặn theo bom hàng.
    public static string? Blocker(
        bool marketSupported,
        IReadOnlyCollection<string> providers,
        Func<string, bool> providerSupportsCod,
        decimal total,
        decimal maxAmount,
        int refusals,
        int refusalLimit)
    {
        if (!marketSupported)
            return MarketMessage;
        if (providers.Count == 0 || providers.Any(x => !providerSupportsCod(x)))
            return ProviderMessage;
        if (maxAmount > 0 && total > maxAmount)
            return $"Đơn trên {maxAmount.ToString("#,0", VietnameseNumbers)} ₫ cần thanh toán trước (không hỗ trợ thanh toán khi nhận hàng).";
        if (refusalLimit > 0 && refusals >= refusalLimit)
            return RefusedMessage;
        return null;
    }

    // Hãng của rate đang chọn ở mọi kiện của phiên (rate cũ không có mã hãng = EasyPost)
    public static IReadOnlySet<string> SelectedProviders(IEnumerable<CheckoutShipmentCache> items) =>
        SelectedProviders(items.Select(x => (x.Shipments, x.ShippingMethods)));

    // Cùng luật cho phương án giao lập lại khi đổi địa chỉ đơn (ItemShippingOptionDto)
    public static IReadOnlySet<string> SelectedProviders(IEnumerable<ItemShippingOptionDto> items) =>
        SelectedProviders(items.Select(x => (x.Shipments, x.ShippingMethods)));

    private static IReadOnlySet<string> SelectedProviders(
        IEnumerable<(List<ItemShipmentDto> Shipments, List<ItemShippingMethodDto> ShippingMethods)> items)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            var method = item.ShippingMethods.FirstOrDefault(x => x.IsSelected)?.Method;
            if (method == null)
                continue;
            foreach (var shipment in item.Shipments)
            {
                var rate = shipment.ShippingResponse.Rates.FirstOrDefault(x => x.Method == method);
                if (rate != null)
                    result.Add(LegacyShippingProvider.Resolve(rate.ProviderCode ?? shipment.ShippingResponse.ExternalProviderCode));
            }
        }
        return result;
    }
}

// Mức phí thu hộ khách trả của shop (cài đặt kinh doanh), snapshot lên đơn lúc đặt để đổi địa chỉ tính lại đúng mức cũ
public sealed record CodFeeTerms(decimal FixedAmount, int PerMille)
{
    public static readonly CodFeeTerms None = new(0m, 0);
}

public static class CodFeeRules
{
    // Phí thu hộ khách trả (design/cod.md §5, user 2026-11-06: shop tự đặt) = cố định + tổng đơn trước phí × ‰ (làm tròn theo tiền tệ)
    public static decimal Fee(decimal baseTotal, CodFeeTerms terms, string currency) =>
        Math.Max(0m, terms.FixedAmount)
        + (terms.PerMille <= 0 ? 0m : CurrencyPrecision.Round(Math.Max(0m, baseTotal) * terms.PerMille / 1000m, currency));

    public static decimal Fee(decimal baseTotal, int fixedAmount, int perMille, string currency) =>
        Fee(baseTotal, new CodFeeTerms(fixedAmount, perMille), currency);
}

public static class CodAmountRules
{
    // Mỗi kiện (một đơn của hãng) thu = phần tiền khách thực trả (hàng + add-on + phí ship, đã trừ khuyến mãi / điểm) của các đơn vị
    // hàng trong kiện (kể cả phần phí thu hộ của dòng). Một dòng nằm ở nhiều kiện → chia lũy kế theo thứ tự kiện (OrderItemPricing.ShareForUnits): tổng các kiện = đúng
    // tiền của dòng. items: (OrderItemId, Quantity, Total khách trả của dòng); lines: (ParcelId, OrderItemId, Quantity) của mọi kiện giao hàng.
    public static Dictionary<int, decimal> PerParcel(
        IReadOnlyCollection<(int OrderItemId, int Quantity, decimal Total)> items,
        IReadOnlyCollection<(int ParcelId, int OrderItemId, int Quantity)> lines,
        string currency)
    {
        var result = lines.Select(x => x.ParcelId).Distinct().ToDictionary(x => x, _ => 0m);
        foreach (var item in items)
        {
            var before = 0;
            foreach (var line in lines.Where(x => x.OrderItemId == item.OrderItemId && x.Quantity > 0).OrderBy(x => x.ParcelId))
            {
                var units = Math.Min(line.Quantity, item.Quantity - before);
                if (units <= 0)
                    break;
                result[line.ParcelId] += OrderItemPricing.ShareForUnits(item.Total, item.Quantity, before, units, currency);
                before += units;
            }
        }
        return result;
    }
}
