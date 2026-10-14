public enum PaymentStatus
{
    Pending = 0,
    Paid = 1,
    Failed = 2,
    // Đã hoàn toàn bộ số tiền đã thu
    Refunded = 3,
    // Đã hoàn một phần (trả hàng một phần): phần còn lại vẫn là doanh thu
    PartiallyRefunded = 4
}
