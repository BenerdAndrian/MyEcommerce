public interface IShipmentService
{
    // Danh sách shipment (OrderWarehouseShipment) của 1 order, gộp mọi warehouse
    Task<List<ShipmentSummaryDto>> GetOrderShipmentsAsync(int orderId);
}
