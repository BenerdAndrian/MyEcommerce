using es;

// Bảo hiểm vận chuyển do khách chọn ở checkout (mặc định không mua). Khi chọn: mọi báo giá và label của
// đơn khai báo giá trị = UnitPrice × số lượng của các item trong kiện, nên phí khách trả = phí carrier thu.
// Không chọn: báo giá và label không khai báo giá trị (không bảo hiểm). Quà tặng không có giá trị khai báo.
public static class ShippingInsurance
{
    public static IReadOnlyDictionary<int, decimal>? UnitValues(CheckoutSession session) =>
        session.ShippingInsuranceSelected
            ? session.CheckoutItems
                .GroupBy(x => x.ProductVariantId)
                .ToDictionary(g => g.Key, g => g.First().UnitPrice)
            : null;

    public static IReadOnlyDictionary<int, decimal>? UnitValues(bool selected, IEnumerable<OrderItem> items) =>
        selected
            ? items
                .Where(x => !x.IsFreeLine)
                .GroupBy(x => x.ProductVariantID)
                .ToDictionary(g => g.Key, g => g.First().UnitPrice)
            : null;

    public static decimal InsuredValue(CheckoutSession session) =>
        session.ShippingInsuranceSelected
            ? session.CheckoutItems.Sum(x => x.UnitPrice * x.Quantity)
            : 0m;
}
