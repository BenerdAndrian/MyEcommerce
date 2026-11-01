// 2026-11-01: điểm mở rộng của pipeline mua nhãn cho shipment after-sale — kiểm điều kiện nghiệp vụ trước khi gọi hãng
// (vd. trả hàng do khách: phí thật vượt tiền hoàn → khách trả phần chênh trước). Ném lỗi = không mua; không áp cho shipment của đơn gốc.
public interface IAfterSaleLabelPurchaseGuard
{
    // rate: đúng giá đang mua (hãng, dịch vụ, số tiền, tiền tệ) — guard so được cả dịch vụ đã báo phí cho khách
    Task EnsureCanBuyAsync(OrderWarehouseShipment shipment, ShippingRateResultClassified rate, CancellationToken cancellationToken);
}
