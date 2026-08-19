using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using es;
//1 order có nhiều record shipment nếu phải split
[Table("Shipments")]
public class Shipment
{
    [Key]
    public int ShipmentId { get; set; }

    // Order
    public int OrderId { get; set; }
    //lưu warehouseid vì 1 order có thể split nhiều shipments
    public int warehouseId {set;get;}
    public virtual Order Order { get; set; } = null!;

    // Shipping method
    public int ShippingMethodId { get; set; }
    public virtual ShippingMethod ShippingMethod { get; set; } = null!;

    // Shipping provider
    public int ShipmentProviderId { get; set; }
    public virtual ShipmentProvider ShipmentProvider { get; set; } = null!;

    public string? TrackingNumber { get; set; }

    public ShipmentStatus ShipmentStatus { get; set; }

    public decimal ShippingFee { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? PickedUpAt { get; set; }

    public DateTime? DeliveredAt { get; set; }
}