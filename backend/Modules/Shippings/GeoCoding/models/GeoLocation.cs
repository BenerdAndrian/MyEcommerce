namespace Application.Common.Geocoding;

public class GeoLocation
{
    public double Latitude { get; set; }

    public double Longitude { get; set; }

    public string? Confidence { get; set; }

    public string? Accuracy { get; set; }

    public double? Relevance { get; set; }

    public bool IsReliable { get; set; }
}