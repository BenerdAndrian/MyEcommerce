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
    CustomerReceived,
    // s15v DineIn (TB2): hóa đơn bàn đang mở tại cửa hàng — gọi thêm món được, chưa thanh toán, hàng / nguyên liệu đang giữ ở kho
    // cửa hàng; thanh toán xong → Delivered như đơn tại quầy. Luồng online (xác nhận, đóng gói, hết hạn) không đụng trạng thái này.
    Open
}
