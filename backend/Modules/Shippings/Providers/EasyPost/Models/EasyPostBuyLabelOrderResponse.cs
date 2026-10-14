using System.Text.Json.Serialization;

public class EasyPostBuyLabelOrderResponse
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = null!;

    [JsonPropertyName("object")]
    public string Object { get; set; } = null!;

    [JsonPropertyName("created_at")]
    public DateTime? CreatedAt { get; set; }

    [JsonPropertyName("updated_at")]
    public DateTime? UpdatedAt { get; set; }

    [JsonPropertyName("shipments")]
    public List<EasyPostBuyLabelShipmentResponse> Shipments { get; set; }
        = [];
}