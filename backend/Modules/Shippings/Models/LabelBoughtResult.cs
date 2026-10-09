public class LabelBoughtResult
{
    public List<ExternalShipment> ExternalShipments { get; set; } = [];
}

public class ExternalShipment
{
    public int ParcelId { get; set; }

    public string ExternalShipmentId { get; set; } = null!;
    public string ExternalRateId{set;get;} = null!;
    public decimal Rate{set;get;}
    public string Currency{set;get;}
    public string TrackingId { get; set; } = null!;

    public string TrackingCode { get; set; } = null!;
    public string TrackingUrl{set;get;}
    public string Carrier{set;get;}
    public string Service{set;get;}
    public int DeliveryDays{set;get;}
    public string LabelUrl { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public ShipmentStatus Status { get; set; }
}