using System.Text.Json.Serialization;

public class EasyPostMessage
{
    [JsonPropertyName("carrier")]
    public string? Carrier { get; set; }

    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }
}