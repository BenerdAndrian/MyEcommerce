using System.Text.Json.Serialization;

namespace Infrastructure.Geocoding.Mapbox;

public class MapboxGeocodingResponse
{
    [JsonPropertyName("features")]
    public List<MapboxFeature> Features { get; set; } = [];
}

public class MapboxFeature
{
    [JsonPropertyName("geometry")]
    public MapboxGeometry Geometry { get; set; } = null!;

    [JsonPropertyName("properties")]
    public MapboxFeatureProperties Properties { get; set; } = null!;
}

public class MapboxGeometry
{
    [JsonPropertyName("coordinates")]
    public List<double> Coordinates { get; set; } = [];
}

public class MapboxFeatureProperties
{
    [JsonPropertyName("feature_type")]
    public string? FeatureType { get; set; }

    [JsonPropertyName("relevance")]
    public double? Relevance { get; set; }

    [JsonPropertyName("coordinates")]
    public MapboxCoordinates? Coordinates { get; set; }

    [JsonPropertyName("match_code")]
    public MapboxMatchCode? MatchCode { get; set; }
}

public class MapboxCoordinates
{
    [JsonPropertyName("longitude")]
    public double Longitude { get; set; }

    [JsonPropertyName("latitude")]
    public double Latitude { get; set; }

    [JsonPropertyName("accuracy")]
    public string? Accuracy { get; set; }
}

public class MapboxMatchCode
{
    [JsonPropertyName("address_number")]
    public string? AddressNumber { get; set; }

    [JsonPropertyName("street")]
    public string? Street { get; set; }

    [JsonPropertyName("postcode")]
    public string? Postcode { get; set; }

    [JsonPropertyName("place")]
    public string? Place { get; set; }

    [JsonPropertyName("region")]
    public string? Region { get; set; }

    [JsonPropertyName("locality")]
    public string? Locality { get; set; }

    [JsonPropertyName("country")]
    public string? Country { get; set; }

    [JsonPropertyName("confidence")]
    public string? Confidence { get; set; }
}