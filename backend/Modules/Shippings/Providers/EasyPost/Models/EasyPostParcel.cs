using System.Text.Json.Serialization;

public class EasyPostParcel
{
    [JsonPropertyName("length")]
    public decimal Length { get; set; }

    [JsonPropertyName("width")]
    public decimal Width { get; set; }

    [JsonPropertyName("height")]
    public decimal Height { get; set; }

    [JsonPropertyName("weight")]
    public decimal Weight { get; set; }
}