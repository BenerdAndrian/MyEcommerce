// Payment của đơn hàng (mặc định) hoặc khoản thu thêm của after-sale (Payment.AfterSaleId)
public enum PaymentPurpose
{
    Order = 0,
    // Hàng đổi đắt hơn giá đã trả của hàng trả (policy 22)
    AfterSalePriceGap = 1,
    // Kiểm định không đạt: phí ship 2 chiều để nhận lại hàng (policy 23)
    AfterSaleShipping = 2
}
