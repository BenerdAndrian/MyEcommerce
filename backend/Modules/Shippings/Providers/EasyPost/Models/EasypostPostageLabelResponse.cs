public class EasyPostPostageLabelResponse
{
    public string Id { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime LabelDate { get; set; }

    public string LabelResolution { get; set; } = null!;

    public string LabelSize { get; set; } = null!;

    public string LabelType { get; set; } = null!;

    public string LabelFileType { get; set; } = null!;

    public string? LabelUrl { get; set; }

    public string? LabelPdfUrl { get; set; }

    public string? LabelZplUrl { get; set; }

    public string? LabelEpl2Url { get; set; }
}