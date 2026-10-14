// Trạng thái fulfillment của cả đơn hàng.
// PendingConfirmation/Confirmed do luồng đặt hàng + admin xác nhận;
// từ Packing trở đi được OrderFulfillmentStatusCalculator tính từ các OrderWarehouse.
// Thanh toán theo dõi riêng bằng PaymentStatus.
public enum OrderFulfillmentStatus
{
    PendingConfirmation,
    Confirmed,
    Packing,
    PackingConfirmed,
    LabelPurchased,
    InTransit,
    OutForDelivery,
    PartiallyDelivered,
    Delivered,
    Completed,
    PartiallyCancelled,
    Cancelled,
    PartiallyReturned,
    Returned,
    // Khách chủ động xác nhận đã nhận hàng sau khi carrier báo Delivered. Completed chỉ khi
    // mọi item đã chốt (OrderCompletionRules). Thêm cuối enum: giữ nguyên giá trị int đã lưu.
    CustomerReceived
}
