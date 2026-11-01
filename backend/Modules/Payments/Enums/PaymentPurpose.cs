// Payment của đơn hàng (mặc định) hoặc khoản thu thêm của after-sale (Payment.AfterSaleId)
public enum PaymentPurpose
{
    Order = 0,
    // Hàng đổi đắt hơn giá đã trả của hàng trả (policy 22)
    AfterSalePriceGap = 1,
    // Kiểm định không đạt: phí ship 2 chiều để nhận lại hàng (policy 23)
    AfterSaleShipping = 2,
    // Trả hàng do khách (đổi ý / không giống hình): phí ship trả vượt phần trừ được vào tiền hoàn → khách trả phần chênh trước khi mua nhãn
    AfterSaleReturnShippingDifference = 3,
    // 2026-11-01: đổi hàng vì đổi ý, khách chịu phí gửi hàng đổi — PHẦN BÙ khi giá nhãn thật vượt số đã thu (dòng TopUp, AfterSaleCharges)
    AfterSaleReplacementShipping = 4,
    // 2026-11-01: khoản thu gộp của đổi hàng (chênh lệch giá + phí gửi hàng đổi mọi kho), chi tiết ở AfterSaleChargeLines
    AfterSaleExchangeCharge = 5
}
