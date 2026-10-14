public enum AfterSaleRequestStatus
{
    Approved,
    Declined,
    Pending,
    Cancelled,
    // Admin đóng request đã duyệt vì khách không bàn giao hàng trả (sau khi quá hạn và đã xem xét).
    // Thêm cuối enum: giữ giá trị int đã lưu.
    ClosedNotReturned
}
