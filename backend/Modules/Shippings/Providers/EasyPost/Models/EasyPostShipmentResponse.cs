using System.Text.Json.Serialization;

public class EasyPostShipmentResponse
{
     [JsonPropertyName("id")]
    public string Id { get; set; } = null!;

    [JsonPropertyName("from_address")]
    public EasyPostAddress FromAddress { get; set; } = null!;

    [JsonPropertyName("to_address")]
    public EasyPostAddress ToAddress { get; set; } = null!;

    [JsonPropertyName("rates")]
    public List<EasyPostRate> Rates { get; set; } = [];

    [JsonPropertyName("options")]
    public EasyPostShipmentOptions Options { get; set; } = null!;

    [JsonPropertyName("parcel")]
    public EasyPostParcel Parcel { get; set; } = null!;

    [JsonPropertyName("messages")]
    public List<EasyPostMessage> Messages { get; set; } = [];
}