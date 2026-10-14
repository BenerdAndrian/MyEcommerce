// Vai trò của 1 OrderWarehouseShipment thuộc after-sale (OrderWarehouseShipment.AftersaleId).
// Shipment after-sale không tham gia tính trạng thái giao hàng của đơn gốc.
public enum AfterSaleShipmentPurpose
{
    // Khách → kho nhận hàng trả (ShippingType.ReturnShipment)
    Return = 1,
    // Kho → khách: hàng đổi (giữ tồn lúc phân bổ, bán khi rời kho)
    Replacement = 2,
    // Kho → khách: gửi trả lại hàng không đạt kiểm định (không đụng tồn kho)
    SendBack = 3
}
