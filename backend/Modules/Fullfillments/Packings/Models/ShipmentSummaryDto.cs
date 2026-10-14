//để hiển thị shipment ở cấp orderWarehouse(hiển thị data đơn giản, ko phải xem chi tiết)
public class ShipmentSummaryDto
{
    public int Id { get; set; }
    public OrderWarehouseShipmentStatus Status { get; set; }
    public string? ShippingMethod { get; set; }

    public decimal CheckoutShippingCost { get; set; }
    public decimal ActualShippingCost { get; set; }

    public int ParcelCount { get; set; }
    public int ItemQuantity { get; set; }
}