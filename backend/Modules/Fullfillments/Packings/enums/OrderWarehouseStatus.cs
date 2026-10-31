// Trạng thái phần đơn hàng giao từ 1 warehouse.
// Packing..Returned được tính từ các shipment bởi OrderWarehouseStatusCalculator.
public enum OrderWarehouseStatus
{
  // Đã phân bổ, chờ đơn được xác nhận/thanh toán
  Pending,
  Packing,
  PackingConfirmed,
  LabelPurchased,
  PickedUp,
  InTransit,
  OutForDelivery,
  PartiallyDelivered,
  Delivered,
  PartiallyCancelled,
  Cancelled,
  PartiallyReturned,
  Returned,
  // After-sale
  Return,
  Exchange,
  // 2026-10-31: có shipment giao thất bại / đang hoàn về (thêm cuối, giữ giá trị int đã lưu)
  DeliveryFailed
}
