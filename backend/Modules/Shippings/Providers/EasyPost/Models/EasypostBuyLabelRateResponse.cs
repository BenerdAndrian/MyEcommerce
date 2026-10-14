using System.Text.Json.Serialization;

public class EasyPostBuyLabelRateResponse
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = null!;

    [JsonPropertyName("service")]
    public string Service { get; set; } = null!;

    [JsonPropertyName("carrier")]
    public string Carrier { get; set; } = null!;

    [JsonPropertyName("rate")]
    public string Rate { get; set; } = null!;

    [JsonPropertyName("currency")]
    public string Currency { get; set; } = null!;

    [JsonPropertyName("delivery_days")]
    public int? DeliveryDays { get; set; }

    [JsonPropertyName("delivery_date_guaranteed")]
    public bool DeliveryDateGuaranteed { get; set; }
}