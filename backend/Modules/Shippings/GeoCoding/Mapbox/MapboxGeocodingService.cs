using System.Globalization;
using System.Net.Http.Json;
using Application.Common.Geocoding;
using Domain.Enums;
using Microsoft.Extensions.Options;

namespace Infrastructure.Geocoding.Mapbox;

public sealed class MapboxGeocodingService : IGeocodingService
{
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
        if (string.IsNullOrWhiteSpace(_options.AccessToken))
            throw new InvalidOperationException(
                "Mapbox access token is not configured.");

        var query = new List<string>();

        Add(query, "address_number", address.AddressNumber);
        Add(query, "street", address.Street);
        Add(query, "locality", address.Ward);
        Add(query, "district", address.District);
        Add(query, "place", address.City);
        Add(query, "region", address.Province);
        Add(query, "postcode", address.PostalCode);
        Add(query, "country", address.CountryCode);

        query.Add($"autocomplete={_options.Autocomplete.ToString().ToLowerInvariant()}");
        query.Add($"limit={Math.Clamp(_options.Limit, 1, 10)}");
        query.Add($"permanent={_options.Permanent.ToString().ToLowerInvariant()}");
        query.Add($"access_token={Uri.EscapeDataString(_options.AccessToken)}");

        var url =
            "search/geocode/v6/forward?" +
            string.Join("&", query);

        using var response = await _httpClient.GetAsync(
            url,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        var result = await response.Content
            .ReadFromJsonAsync<MapboxGeocodingResponse>(
                cancellationToken: cancellationToken);

        var feature = result?.Features.FirstOrDefault();

        if (feature == null ||
            feature.Geometry.Coordinates.Count < 2)
        {
            return null;
        }

        var longitude =
            feature.Properties.Coordinates?.Longitude
            ?? feature.Geometry.Coordinates[0];

        var latitude =
            feature.Properties.Coordinates?.Latitude
            ?? feature.Geometry.Coordinates[1];

        var confidence =
            ParseConfidence(
                feature.Properties.MatchCode?.Confidence);

        var accuracy =
            ParseAccuracy(
                feature.Properties.Coordinates?.Accuracy);

        return new GeoLocation
        {
            Latitude = latitude,
            Longitude = longitude,
            Provider = GeocodingProvider.Mapbox,
            Confidence = confidence,
            Accuracy = accuracy,
            IsReliable = IsReliable(
                confidence,
                accuracy)
        };
    }

    private static void Add(
        List<string> query,
        string name,
        string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;

        query.Add(
            $"{name}={Uri.EscapeDataString(value.Trim())}");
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

    private static bool IsReliable(
        GeocodingConfidence? confidence,
        GeocodingAccuracy? accuracy)
    {
        return (confidence is
                    GeocodingConfidence.Exact or
                    GeocodingConfidence.High)
            && (accuracy is
                    GeocodingAccuracy.Rooftop or
                    GeocodingAccuracy.Parcel or
                    GeocodingAccuracy.Point);
    }
}
