using System.ComponentModel.DataAnnotations.Schema;
using es;

[Table("Shipments")]
public class Shipment
{
    public int ShipmentId { get; set; }

    // Order
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;

    // Shipping method
    public int ShippingMethodId { get; set; }
    public ShippingMethod ShippingMethod { get; set; } = null!;

    // Shipping provider
    public int ShipmentProviderId { get; set; }
    public ShipmentProvider ShipmentProvider { get; set; } = null!;

    public string? TrackingNumber { get; set; }

    public ShipmentStatus ShipmentStatus { get; set; }

    public decimal ShippingFee { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? PickedUpAt { get; set; }

    public DateTime? DeliveredAt { get; set; }
}