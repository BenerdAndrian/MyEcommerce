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
    Returned
}
