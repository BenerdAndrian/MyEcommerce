// Ai trả phí vận chuyển khi khách đổi hàng vì lý do cá nhân (user 2026-11-01): shop chọn qua `AfterSales.ChangeOfMindExchangeShipping`,
// snapshot lên yêu cầu lúc tạo. Đổi vì hàng lỗi / giao nhầm: shop luôn chịu. Nhãn chỉ được mua khi khoản khách phải trả đã thanh toán.
public enum ExchangeShippingPayer
{
    Shop = 0,
    // Khách trả phí gửi hàng về kho; shop trả phí gửi hàng đổi
    CustomerPaysReturn = 1,
    // Khách trả cả hai chiều (mặc định)
    CustomerPaysBoth = 2
}

public static class ExchangeShippingRules
{
    public static ExchangeShippingPayer FromSetting(int value) =>
        Enum.IsDefined(typeof(ExchangeShippingPayer), value) ? (ExchangeShippingPayer)value : ExchangeShippingPayer.CustomerPaysBoth;

    public static bool CustomerPaysReturn(ExchangeReason reason, ExchangeShippingPayer payer) =>
        reason == ExchangeReason.MindChange && payer != ExchangeShippingPayer.Shop;

    // Hàng đổi chỉ tính phí khi shop gửi bằng hãng tới khách; mang tới / nhận tại cửa hàng (R3) không có nhãn của khách
    public static bool CustomerPaysReplacement(ExchangeReason reason, ExchangeShippingPayer payer, bool returnedByCarrier) =>
        reason == ExchangeReason.MindChange && payer == ExchangeShippingPayer.CustomerPaysBoth && returnedByCarrier;

    // Khách phải trả trước bao nhiêu để mua nhãn: phí thật − phần trừ được (tiền hoàn của trả hàng; đổi hàng = 0), không âm
    public static decimal AmountDue(decimal labelCost, decimal deductible) => Math.Max(0m, labelCost - deductible);
}
