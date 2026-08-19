public class ShipmentResponseDto
{
    public int ShipmentId { get; set; }

    // Order
    public int OrderId { get; set; }
    //lưu warehouseid vì 1 order có thể split nhiều shipments
    public int warehouseId {set;get;}

    // Shipping method
    public int ShippingMethodId { get; set; }
    public string ShippingName{set;get;} = null!;
    // Shipping provider
    public int ShipmentProviderId { get; set; }
    public string ShipmentProviderName{set;get;} = null!;

    public string? TrackingNumber { get; set; }

    public ShipmentStatus ShipmentStatus { get; set; }

    public decimal ShippingFee { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? PickedUpAt { get; set; }

    public DateTime? DeliveredAt { get; set; }
}