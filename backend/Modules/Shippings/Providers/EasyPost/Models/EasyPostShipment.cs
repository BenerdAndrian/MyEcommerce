using System.Text.Json.Serialization;

public class EasyPostShipment
{
    [JsonPropertyName("to_address")]
    public EasyPostAddress ToAddress { get; set; } = null!;

    [JsonPropertyName("from_address")]
    public EasyPostAddress FromAddress { get; set; } = null!;

    [JsonPropertyName("parcel")]
    public EasyPostParcel Parcel { get; set; } = null!;
}