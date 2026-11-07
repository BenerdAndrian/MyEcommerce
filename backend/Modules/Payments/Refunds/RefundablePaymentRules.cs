// Một luật một chỗ: khoản thanh toán của đơn được làm gốc hoàn tiền bao nhiêu (trả hàng, chênh lệch đổi hàng, hoàn add-on).
// COD (design/cod.md §6): khách đã trả tiền mặt cho hãng khi nhận hàng → hoàn được ngay cả khi hãng chưa chuyển tiền về
// cho shop (shop chịu dòng tiền), tối đa phần hãng đã thu; chưa giao (chưa thu) thì chưa có gì để hoàn.
public static class RefundablePaymentRules
{
    // null = khoản này chưa thu tiền của khách, không hoàn được
    public static decimal? Base(PaymentStatus status, decimal amount, decimal collectedByCarrier) => status switch
    {
        PaymentStatus.Paid or PaymentStatus.PartiallyRefunded => amount,
        PaymentStatus.Pending when collectedByCarrier > 0m => Math.Min(amount, collectedByCarrier),
        _ => null
    };
}
