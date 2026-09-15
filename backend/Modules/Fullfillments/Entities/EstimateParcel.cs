using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

[Table("EstimateParcels")]
public class EstimateParcel : Entity
{

    public int ShipmentId { get; set; }

    public virtual Shipment Shipment { get; set; } = null!;

    public ParcelEstimateStatus ParcelEstimationStatus { get; set; }

    public decimal ParcelWidth { get; set; }

    public decimal ParcelLength { get; set; }

    public decimal ParcelWeight { get; set; }

    public decimal ParcelHeight { get; set; }
    public string Message{set;get;} = null!;

    public ICollection<OrderItemAvailable> OrderItems { get; set; }
        = new List<OrderItemAvailable>();

   
}