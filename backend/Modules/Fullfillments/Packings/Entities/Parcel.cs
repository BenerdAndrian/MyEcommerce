using System.ComponentModel.DataAnnotations.Schema;

[Table("Parcel")]
public class Parcel : Entity
{
    public int OrderWarehouseShipmentId { get; set; }

    public virtual OrderWarehouseShipment OrderWarehouseShipment
        { get; set; } = null!;

    public ParcelEstimateStatus ParcelEstimationStatus { get; set; }

    public string? Message { get; set; }

    public decimal ParcelWidth { get; set; }

    public decimal ParcelLength { get; set; }

    public decimal ParcelWeight { get; set; }

    public decimal ParcelHeight { get; set; }

    public bool IsOverSized { get; set; }

    public bool IsManuallyAdjusted { get; set; }
    public ParcelStatus Status{set;get;}
    public ICollection<ParcelItem> ParcelItems { get; set; }
        = new List<ParcelItem>();
}