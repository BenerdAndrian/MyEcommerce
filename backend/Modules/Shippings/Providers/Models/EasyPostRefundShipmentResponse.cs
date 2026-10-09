public class EasyPostRefundShipmentResponse
{
    public string Id { get; set; } = string.Empty;

    public string? TrackingCode { get; set; }

    public string? RefundStatus { get; set; }

    public string? Status { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}