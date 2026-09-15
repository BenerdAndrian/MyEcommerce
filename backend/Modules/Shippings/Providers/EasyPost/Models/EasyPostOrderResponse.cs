using System.Text.Json.Serialization;

public class EasyPostOrderResponse
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = null!;

    [JsonPropertyName("to_address")]
    public EasyPostAddress ToAddress { get; set; } = null!;

    [JsonPropertyName("from_address")]
    public EasyPostAddress FromAddress { get; set; } = null!;

    [JsonPropertyName("shipments")]
    public List<EasyPostShipmentResponse> Shipments { get; set; } = [];

    [JsonPropertyName("rates")]
    public List<EasyPostRate> Rates { get; set; } = [];
}