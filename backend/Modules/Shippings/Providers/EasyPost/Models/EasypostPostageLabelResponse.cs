using System.Text.Json.Serialization;

public class EasyPostPostageLabelResponse
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = null!;

    [JsonPropertyName("created_at")]
    public DateTime? CreatedAt { get; set; }

    [JsonPropertyName("updated_at")]
    public DateTime? UpdatedAt { get; set; }

    [JsonPropertyName("label_date")]
    public DateTime? LabelDate { get; set; }

    [JsonPropertyName("label_resolution")]
    public int? LabelResolution { get; set; }

    [JsonPropertyName("label_size")]
    public string LabelSize { get; set; } = null!;

    [JsonPropertyName("label_type")]
    public string LabelType { get; set; } = null!;

    [JsonPropertyName("label_file_type")]
    public string LabelFileType { get; set; } = null!;

    [JsonPropertyName("label_url")]
    public string? LabelUrl { get; set; }

    [JsonPropertyName("label_pdf_url")]
    public string? LabelPdfUrl { get; set; }

    [JsonPropertyName("label_zpl_url")]
    public string? LabelZplUrl { get; set; }

    [JsonPropertyName("label_epl2_url")]
    public string? LabelEpl2Url { get; set; }
}