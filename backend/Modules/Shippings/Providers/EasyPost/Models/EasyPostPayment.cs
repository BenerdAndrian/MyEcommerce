using System.Text.Json.Serialization;

public class EasyPostPayment
{
    [JsonPropertyName("type")]
    public string? Type { get; set; }
}