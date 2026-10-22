using System.Text.Json.Serialization;

// Refund object của POST /refunds (tài liệu EasyPost, snake_case). Thiếu JsonPropertyName thì
// tracking_code/shipment_id không bind (ReadFromJsonAsync dùng camelCase) → void nhiều parcel luôn rỗng (s15g).
public class EasyPostRefundResponse
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("object")]
    public string Object { get; set; } = string.Empty;

    [JsonPropertyName("tracking_code")]
    public string? TrackingCode { get; set; }

    [JsonPropertyName("confirmation_number")]
    public string? ConfirmationNumber { get; set; }

    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [JsonPropertyName("carrier")]
    public string? Carrier { get; set; }

    [JsonPropertyName("shipment_id")]
    public string? ShipmentId { get; set; }

    [JsonPropertyName("created_at")]
    public DateTime CreatedAt { get; set; }

    [JsonPropertyName("updated_at")]
    public DateTime UpdatedAt { get; set; }
}
