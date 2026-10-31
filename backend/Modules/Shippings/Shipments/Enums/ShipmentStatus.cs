// Trạng thái tracking của carrier cho 1 shipment.
// Trước đây PickedUp..Cancelled được đánh số tay (1..7) trùng giá trị với
// PackingConfirmed/PickUpScheduled; nay để enum tự đánh số tuần tự.
public enum ShipmentStatus
{
    //khi admin confirm order
    Packing,
    PackingConfirmed,
    //chờ carrier đến lấy hàng
    PickUpScheduled,

    PickedUp,
    InTransit,
    OutForDelivery,
    Delivered,
    DeliveryFailed,
    Returned,
    Cancelled,
    // 2026-10-31: hãng báo sự cố (GHN exception / lost / damage / scrap): không đổi trạng thái kiện,
    // ghi vào hành trình + báo Admin và kho để xử lý (bồi thường, gửi lại, hoàn tiền)
    Exception
}
