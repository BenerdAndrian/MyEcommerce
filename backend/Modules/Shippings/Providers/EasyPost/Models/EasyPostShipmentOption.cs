using System.Text.Json.Serialization;

public class EasyPostShipmentOptions
{
    [JsonPropertyName("currency")]
    public string? Currency { get; set; }

    [JsonPropertyName("payment")]
    public EasyPostPayment Payment { get; set; } = null!;

    [JsonPropertyName("date_advance")]
    public int DateAdvance { get; set; }
}