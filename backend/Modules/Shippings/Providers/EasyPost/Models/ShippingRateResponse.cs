public class ShippingRateResponse
{
    public string? ExternalOrderId { get; set; }

    public List<ShippingRateShipmentResult> Shipments { get; set; } = [];

    public List<ShippingRateResultClassified> Rates { get; set; } = [];
}

public class ShippingRateShipmentResult
{
    public int ParcelId{set;get;}
    public string ShipmentId { get; set; } = null!;
}

public class ShippingRateResult
{
    public string RateId { get; set; } = null!;
    public string Service { get; set; } = null!;
    public string Carrier { get; set; } = null!;
    public decimal Rate { get; set; }
    public string Currency { get; set; } = null!;
    public int? DeliveryDays { get; set; }
    public bool DeliveryDateGuaranteed { get; set; }
}