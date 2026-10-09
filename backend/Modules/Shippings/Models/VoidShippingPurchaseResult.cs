public class VoidShippingPurchaseResult
{

    public string? ExternalOrderId { get; set; }

     public List<VoidExternalRefund> ExternalRefunds { get; set; } = [];
}

public class VoidShippingParcelResult
{
    public string? ExternalShipmentId { get; set; }

    public bool Success { get; set; }
    public string? TrackingCode { get; set; }

    public string? Status { get; set; }

    public string? ErrorMessage { get; set; }
}