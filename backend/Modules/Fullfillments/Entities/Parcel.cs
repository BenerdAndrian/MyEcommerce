using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using ef;
using es;
using Microsoft.EntityFrameworkCore;

[Table("Parcel")]
public class Parcel : Entity
{
    public int ShipmentId { get; set; }

    public virtual Shipment Shipment { get; set; } = null!;

    public ParcelEstimateStatus ParcelEstimationStatus { get; set; }
    public string Message{set;get;} = null!;

    public decimal ParcelWidth { get; set; }

    public decimal ParcelLength { get; set; }

    public decimal ParcelWeight { get; set; }

    public decimal ParcelHeight { get; set; }

    public ICollection<OrderItem> OrderItems { get; set; }
        = new List<OrderItem>();

   
}