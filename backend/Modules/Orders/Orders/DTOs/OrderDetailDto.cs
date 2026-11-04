using es;

// GET api/Order/me/{orderId}: một đơn của khách, kèm thanh toán và các shipment giao hàng (không gồm shipment after-sale)
public class OrderDetailDto : OrderResponseDto
{
    // Tài khoản đặt đơn (màn quản trị mở tài khoản khách từ đơn)
    public int UserId { get; set; }
    public OrderPaymentSummaryDto? Payment { get; set; }
    public List<OrderShipmentSummaryDto> Shipments { get; set; } = new();
}

public class OrderPaymentSummaryDto
{
    public string PaymentMethodCode { get; set; } = null!;
    public string PaymentMethodName { get; set; } = null!;
    // true = thanh toán online (VNPay): còn Pending và chưa quá PaymentExpiresAt thì tạo lại link được
    public bool IsOnline { get; set; }
    public PaymentStatus Status { get; set; }
    public decimal Amount { get; set; }
    public DateTime? PaidAt { get; set; }
}

public class OrderShipmentSummaryDto
{
    public int ShipmentId { get; set; }
    public int WarehouseId { get; set; }
    public string? WarehouseName { get; set; }
    public OrderWarehouseShipmentStatus Status { get; set; }
    public string? ShippingMethodName { get; set; }
    public string? Carrier { get; set; }
    // Có sau khi kho mua label; tra hành trình: GET api/Shipment/ShipmentTrackingEvents/{orderId}
    public string? TrackingCode { get; set; }
    public DateTime? LabelPurchasedAt { get; set; }
    public int ParcelCount { get; set; }
}
