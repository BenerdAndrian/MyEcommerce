public class EasyPostRefundResponse
{
     public string Id { get; set; } = string.Empty;

    public string Object { get; set; } = string.Empty;

    public string? TrackingCode { get; set; }

    public string? ConfirmationNumber { get; set; }

    public string? Status { get; set; }

    public string? Carrier { get; set; }

    public string? ShipmentId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}