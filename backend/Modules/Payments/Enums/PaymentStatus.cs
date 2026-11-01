public enum PaymentStatus
{
    Pending = 0,
    Paid = 1,
    Failed = 2,
    // Đã hoàn toàn bộ số tiền đã thu
    Refunded = 3,
    // Đã hoàn một phần (trả hàng một phần): phần còn lại vẫn là doanh thu
    PartiallyRefunded = 4,
    // 2026-11-01: khoản thu after-sale chưa trả được miễn (Admin duyệt chênh lệch phí ship) — không còn phải thanh toán
    Cancelled = 5
}
