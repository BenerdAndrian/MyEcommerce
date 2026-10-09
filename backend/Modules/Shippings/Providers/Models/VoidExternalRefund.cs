public class VoidExternalRefund
{
    public int ParcelId { get; set; }

    public string RefundId { get; set; } = string.Empty;

    public string? ExternalShipmentId { get; set; }

    public string? TrackingCode { get; set; }

    public string? Status { get; set; }

    public bool Success { get; set; }
}