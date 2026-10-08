using System.Net;
using System.Net.Http.Json;
using Application.Common.Geocoding;
using Microsoft.Extensions.Options;

namespace Infrastructure.Geocoding.Mapbox;

public class MapboxGeocodingService : IGeoCodingProvider
{
    public string GeoCodingProviderCode =>
        GeocodingProviderCodes.Mapbox;

    private readonly HttpClient _httpClient;
    private readonly MapboxOptions _options;

    public MapboxGeocodingService(
        HttpClient httpClient,
        IOptions<MapboxOptions> options)
    {
        _httpClient = httpClient;
        _options = options.Value;
    }

    public async Task<GeoLocation?> GeocodeAsync(
        GeoCodingAddress address,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(address.CountryCode))
            throw new ArgumentException(
                "Country code is required.",
                nameof(address));

        if (string.IsNullOrWhiteSpace(_options.AccessToken))
            throw new InvalidOperationException(
                "Mapbox access token is not configured.");

        var queryParams = new List<string>();

        AddParameter(
            queryParams,
            "country",
            address.CountryCode);

        AddParameter(
            queryParams,
            "address_number",
            address.AddressNumber);

        AddParameter(
            queryParams,
            "street",
            address.Street);

        AddParameter(
            queryParams,
            "locality",
            address.Ward);

        AddParameter(
            queryParams,
            "district",
            address.District);

        AddParameter(
            queryParams,
            "place",
            address.City);

        AddParameter(
            queryParams,
            "region",
            address.Province);

        AddParameter(
            queryParams,
            "postcode",
            address.PostalCode);

        AddParameter(
            queryParams,
            "limit",
            Math.Clamp(
                _options.Limit,
                1,
                10)
            .ToString());

        AddParameter(
            queryParams,
            "autocomplete",
            _options.Autocomplete
                .ToString()
                .ToLowerInvariant());

        AddParameter(
            queryParams,
            "permanent",
            _options.Permanent
                .ToString()
                .ToLowerInvariant());

        AddParameter(
            queryParams,
            "access_token",
            _options.AccessToken);

        var url =
            $"search/geocode/v6/forward?{string.Join("&", queryParams)}";

        using var response = await _httpClient.GetAsync(
            url,
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();

        var result =
            await response.Content.ReadFromJsonAsync<MapboxGeocodingResponse>(
                cancellationToken: cancellationToken);

        var feature =
            result?.Features.FirstOrDefault();

        if (feature == null)
            return null;

        if (feature.Geometry.Coordinates.Count < 2)
            return null;

        var longitude =
            feature.Geometry.Coordinates[0];

        var latitude =
            feature.Geometry.Coordinates[1];

        var confidence =
     ParseConfidence(
         feature.Properties.MatchCode?.Confidence);

        var accuracy =
            ParseAccuracy(
                feature.Properties.Coordinates?.Accuracy);

        return new GeoLocation
        {
            Longitude = longitude,
            Latitude = latitude,
            Confidence = confidence,
            Accuracy = accuracy,
            IsReliable = IsReliable(
                confidence,
                accuracy)
        };
    }

private static GeocodingConfidence? ParseConfidence(
    string? value)
{
    return value?.ToLowerInvariant() switch
    {
        "exact" => GeocodingConfidence.Exact,
        "high" => GeocodingConfidence.High,
        "medium" => GeocodingConfidence.Medium,
        "low" => GeocodingConfidence.Low,
        _ => null
    };
}

private static GeocodingAccuracy? ParseAccuracy(
    string? value)
{
    return value?.ToLowerInvariant() switch
    {
        "rooftop" => GeocodingAccuracy.Rooftop,
        "parcel" => GeocodingAccuracy.Parcel,
        "point" => GeocodingAccuracy.Point,
        "interpolated" => GeocodingAccuracy.Interpolated,
        "approximate" => GeocodingAccuracy.Approximate,
        _ => null
    };
}

private static GeocodingRelevance? ParseRelevance(
    string? value)
{
    return value?.ToLowerInvariant() switch
    {
        "high" => GeocodingRelevance.High,
        "medium" => GeocodingRelevance.Medium,
        "low" => GeocodingRelevance.Low,
        _ => null
    };
}
  private static bool IsReliable(
    GeocodingConfidence? confidence,
    GeocodingAccuracy? accuracy)
{
    var goodConfidence =
        confidence is
            GeocodingConfidence.Exact or
            GeocodingConfidence.High;

    var goodAccuracy =
        accuracy is
            GeocodingAccuracy.Rooftop or
            GeocodingAccuracy.Parcel or
            GeocodingAccuracy.Point;

    return goodConfidence && goodAccuracy;
}

    private static void AddParameter(
        List<string> parameters,
        string name,
        string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;

        parameters.Add(
            $"{name}={Uri.EscapeDataString(value.Trim())}");
    }
}