// Giá trị số đã lưu trong DB: chỉ THÊM vào cuối, không đổi thứ tự
public enum NotificationTypes
{
    OrderConfirmed,
    OrderProcessing,
    OrderShipping,
    OrderDelivered,
    OrderReviewed,
    ProductOnSales,
    OrderPlaced,
    OrderPaid,
    OrderCancelled,
    OrderCompleted,
    OrderRefunded,
    OrderNeedsConfirmation,
    PackingTaskAssigned,
    OrderPaymentExpired,
    ReportCreated,
    ReportResolved,
    CommentHidden
}
