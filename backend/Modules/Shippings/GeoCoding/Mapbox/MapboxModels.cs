using System.Text.Json.Serialization;

namespace Infrastructure.Geocoding.Mapbox;

internal sealed class MapboxGeocodingResponse
{
    [JsonPropertyName("features")]
    public List<MapboxFeature> Features { get; set; } = [];
}

internal sealed class MapboxFeature
{
    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("geometry")]
    public MapboxGeometry Geometry { get; set; } = new();

    [JsonPropertyName("properties")]
    public MapboxProperties Properties { get; set; } = new();
}

internal sealed class MapboxGeometry
{
    [JsonPropertyName("coordinates")]
    public List<double> Coordinates { get; set; } = [];
}

internal sealed class MapboxProperties
{
    [JsonPropertyName("feature_type")]
    public string? FeatureType { get; set; }

    [JsonPropertyName("coordinates")]
    public MapboxCoordinateProperties? Coordinates { get; set; }

    [JsonPropertyName("match_code")]
    public MapboxMatchCode? MatchCode { get; set; }
}

internal sealed class MapboxCoordinateProperties
{
    [JsonPropertyName("accuracy")]
    public string? Accuracy { get; set; }

    [JsonPropertyName("longitude")]
    public double? Longitude { get; set; }

    [JsonPropertyName("latitude")]
    public double? Latitude { get; set; }
}

internal sealed class MapboxMatchCode
{
    [JsonPropertyName("confidence")]
    public string? Confidence { get; set; }
}
