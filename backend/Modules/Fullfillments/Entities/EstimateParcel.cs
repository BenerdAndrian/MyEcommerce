using System.ComponentModel.DataAnnotations.Schema;
using es;

[Table("EstimateParcels")]
public class EstimateParcel : Entity
{
    public int OrderId { get; set; }

    public virtual Order Order { get; set; } = null!;

    public int WarehouseId { get; set; }

    public virtual Warehouse Warehouse { get; set; } = null!;

    public int EstimatedShipmentId { get; set; }

    public virtual EstimatedShipment Shipment { get; set; } = null!;

    public ParcelEstimateStatus EstimateStatus{set;get;}

    public decimal ParcelWidth { get; set; }

    public decimal ParcelLength { get; set; }

    public decimal ParcelWeight { get; set; }

    public decimal ParcelHeight { get; set; }

    public ParcelClassification Classification { get; set; }

    public string Message { get; set; } = string.Empty;

    public ICollection<EstimateParcelItem> EstimatedItems { get; set; }
        = new List<EstimateParcelItem>();
}