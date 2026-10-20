using es;

// GET api/warehouse/orders: hàng đợi việc của kho. Mặc định chỉ phần đơn cần làm (Packing, PackingConfirmed),
// cũ nhất trước (FIFO). Statuses = lọc trạng thái khác (vd. LabelPurchased để xem đơn chờ carrier lấy).
public class WarehouseOrderQueryDto : BaseQueryDto
{
    public int? WarehouseId { get; set; }
    public List<OrderWarehouseStatus>? Statuses { get; set; }
}

public class WarehouseOrderQueueItemDto
{
    public int OrderWarehouseId { get; set; }
    public int OrderId { get; set; }
    public int WarehouseId { get; set; }
    public string WarehouseName { get; set; } = null!;
    public OrderWarehouseStatus Status { get; set; }
    public OrderFulfillmentStatus OrderStatus { get; set; }
    public DateTime OrderCreatedAt { get; set; }
    public string ReceiverName { get; set; } = null!;
    public string? ShippingProvinceName { get; set; }
    public int TotalQuantity { get; set; }
    public int ShipmentCount { get; set; }
    // Shipment giao hàng chưa có label (cần đóng gói / chọn rate / mua label)
    public int ShipmentsWithoutLabel { get; set; }
    // Shipment đã void label (yêu cầu hủy bị từ chối) → cần mua lại
    public int ShipmentsNeedingReplacement { get; set; }
}
