public class VoidShippingPurchaseResult
{
    public bool Success { get; set; }

    public string? ErrorMessage { get; set; }

    public string? ExternalOrderId { get; set; }

    public List<VoidShippingParcelResult> Parcels { get; set; } = [];
}

public class VoidShippingParcelResult
{
    public string? ExternalShipmentId { get; set; }

    public bool Success { get; set; }

    public string? ErrorMessage { get; set; }
}