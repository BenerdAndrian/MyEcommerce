

namespace Application.Common.Geocoding;

public sealed class GeoLocation
{
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public GeoCodingProvider Provider { get; set; }
    public GeocodingConfidence? Confidence { get; set; }
    public GeocodingAccuracy? Accuracy { get; set; }
    public bool IsReliable { get; set; }
}
