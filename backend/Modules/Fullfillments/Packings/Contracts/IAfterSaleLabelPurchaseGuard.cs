// 2026-11-01: điểm mở rộng của pipeline mua nhãn cho shipment after-sale — kiểm điều kiện nghiệp vụ trước khi gọi hãng
// (vd. trả hàng do khách: phí thật vượt tiền hoàn → khách trả phần chênh trước). Ném lỗi = không mua; không áp cho shipment của đơn gốc.
public interface IAfterSaleLabelPurchaseGuard
{
    Task EnsureCanBuyAsync(OrderWarehouseShipment shipment, decimal rate, string currency, CancellationToken cancellationToken);
}
