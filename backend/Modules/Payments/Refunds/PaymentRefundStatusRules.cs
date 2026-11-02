// Một luật một chỗ: khoản hoàn đã xong làm trạng thái thanh toán đổi thế nào. Thêm lý do hoàn mới không phải sửa ở đây:
// mặc định mọi lý do đều trừ vào tiền của khoản, trừ tiền thừa của giao dịch khác (không phải tiền của khoản đó).
public static class PaymentRefundStatusRules
{
    public static bool CountsAgainstPayment(PaymentRefundReason reason) =>
        reason is not (PaymentRefundReason.DuplicatePayment or PaymentRefundReason.SupersededAmount);

    public static PaymentStatus ForPayment(decimal paymentAmount, decimal completedRefunds) =>
        completedRefunds >= paymentAmount ? PaymentStatus.Refunded : PaymentStatus.PartiallyRefunded;

    // Đơn có thể nhiều phần thanh toán (tại quầy): Refunded khi mọi phần đã thu đều hoàn hết; có phần đã hoàn → PartiallyRefunded.
    // null = đơn không có phần nào đã thu (giữ nguyên trạng thái)
    public static PaymentStatus? ForOrder(IReadOnlyCollection<PaymentStatus> orderPayments)
    {
        var received = orderPayments.Where(x => x is PaymentStatus.Paid or PaymentStatus.PartiallyRefunded or PaymentStatus.Refunded).ToList();
        if (received.Count == 0)
            return null;
        if (received.All(x => x == PaymentStatus.Refunded))
            return PaymentStatus.Refunded;
        return received.Any(x => x != PaymentStatus.Paid) ? PaymentStatus.PartiallyRefunded : PaymentStatus.Paid;
    }
}
