using System.Net;
using System.Net.Http.Json;
using Application.Common.Geocoding;
using Microsoft.Extensions.Options;

namespace Infrastructure.Geocoding.Mapbox;

public class MapboxGeocodingService : IGeocodingService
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
        if (string.IsNullOrWhiteSpace(address.CountryCode))
            throw new ArgumentException(
                "Country code is required.",
                nameof(address));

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
            _options.Limit.ToString());

        AddParameter(
            queryParams,
            "autocomplete",
            _options.Autocomplete.ToString().ToLowerInvariant());

        AddParameter(
            queryParams,
            "permanent",
            _options.Permanent.ToString().ToLowerInvariant());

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

        var feature = result?.Features.FirstOrDefault();

        if (feature == null)
            return null;

        if (feature.Geometry.Coordinates.Count < 2)
            return null;

        var longitude = feature.Geometry.Coordinates[0];
        var latitude = feature.Geometry.Coordinates[1];

        var confidence =
            feature.Properties.MatchCode?.Confidence;

        var accuracy =
            feature.Properties.Coordinates?.Accuracy;

        var relevance =
            feature.Properties.Relevance;

        return new GeoLocation
        {
            Longitude = longitude,
            Latitude = latitude,
            Confidence = confidence,
            Accuracy = accuracy,
            Relevance = relevance,
            IsReliable = IsReliable(
                confidence,
                accuracy)
        };
    }

    private static bool IsReliable(
        string? confidence,
        string? accuracy)
    {
        var goodConfidence =
            confidence is "exact" or "high";

        var goodAccuracy =
            accuracy is
                "rooftop" or
                "parcel" or
                "point" or
                "interpolated";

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
            $"{name}={Uri.EscapeDataString(value)}");
    }
}