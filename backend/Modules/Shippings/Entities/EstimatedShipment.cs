using System.ComponentModel.DataAnnotations.Schema;
using es;

[Table("EstimatedShipments")]
public class EstimatedShipment : BaseEntity
{
    public int OrderId { get; set; }

    public int WarehouseId { get; set; }

    public virtual Order Order { get; set; } = null!;

    // Default shipping method
    public int ShippingMethodId { get; set; }

    public virtual ShippingMethod ShippingMethod { get; set; } = null!;

    // Default provider
    public int ShipmentProviderId { get; set; }

    public virtual ShipmentProvider ShipmentProvider { get; set; } = null!;

    public decimal ShippingFee { get; set; }

    public int? DeliveryDays { get; set; }

    public bool? DeliveryDateGuaranteed { get; set; }

    public DateTime? DeliveryDate { get; set; }

    // Chỉ là snapshot/default.
    // Không phải tracking thực tế.
    public ICollection<EstimateParcel> Parcels { get; set; }
        = new List<EstimateParcel>();
}