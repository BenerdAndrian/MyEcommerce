using System.Text.Json.Serialization;

public class EasyPostBuyLabelShipmentResponse
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = null!;

    [JsonPropertyName("created_at")]
    public DateTime? CreatedAt { get; set; }

    [JsonPropertyName("status")]
    public string Status { get; set; } = null!;

    [JsonPropertyName("tracking_code")]
    public string? TrackingCode { get; set; }

    [JsonPropertyName("selected_rate")]
    public EasyPostBuyLabelRateResponse? SelectedRate { get; set; }

    [JsonPropertyName("tracker")]
    public EasyPostTrackerResponse? Tracker { get; set; }

    [JsonPropertyName("postage_label")]
    public EasyPostPostageLabelResponse? PostageLabel { get; set; }
}