public class EasyPostTrackerResponse
{
    public string Id { get; set; } = null!;

    public string? TrackingCode { get; set; }

    public string? Status { get; set; }

    public string? StatusDetail { get; set; }

    public string? Carrier { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public string? PublicUrl { get; set; }
}