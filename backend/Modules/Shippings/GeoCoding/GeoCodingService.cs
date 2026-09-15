using Application.Common.Geocoding;
using Infrastructure.Geocoding.Mapbox;

public class GeocodingService : IGeocodingService
{
    private readonly HttpClient _httpClient;

    public GeocodingService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

  public async Task<GeoLocation?> GeocodeAsync(
    GeoCodingAddress address)
{
    var parameters = new List<string>();

    if (!string.IsNullOrWhiteSpace(address.AddressNumber))
    {
        parameters.Add(
            $"address_number={Uri.EscapeDataString(address.AddressNumber)}");
    }

    if (!string.IsNullOrWhiteSpace(address.Street))
    {
        parameters.Add(
            $"street={Uri.EscapeDataString(address.Street)}");
    }

    if (!string.IsNullOrWhiteSpace(address.Ward))
    {
        parameters.Add(
            $"locality={Uri.EscapeDataString(address.Ward)}");
    }

    if (!string.IsNullOrWhiteSpace(address.District))
    {
        parameters.Add(
            $"district={Uri.EscapeDataString(address.District)}");
    }

    if (!string.IsNullOrWhiteSpace(address.City))
    {
        parameters.Add(
            $"place={Uri.EscapeDataString(address.City)}");
    }

    if (!string.IsNullOrWhiteSpace(address.StateProvince))
    {
        parameters.Add(
            $"region={Uri.EscapeDataString(address.StateProvince)}");
    }

    if (!string.IsNullOrWhiteSpace(address.PostalCode))
    {
        parameters.Add(
            $"postcode={Uri.EscapeDataString(address.PostalCode)}");
    }

    parameters.Add(
        $"country={Uri.EscapeDataString(address.CountryCode)}");

    parameters.Add("limit=1");
    parameters.Add("autocomplete=false");

    if (_options.Permanent)
    {
        parameters.Add("permanent=true");
    }

    var url =
        "search/geocode/v6/forward?" +
        string.Join("&", parameters) +
        $"&access_token={Uri.EscapeDataString(_options.AccessToken)}";

    var response = await _httpClient.GetAsync(url);

    response.EnsureSuccessStatusCode();

    var result =
        await response.Content.ReadFromJsonAsync<MapboxGeocodingResponse>();

    var feature = result?.Features.FirstOrDefault();

    if (feature == null)
        return null;

    var coordinates = feature.Geometry?.Coordinates;

    if (coordinates == null || coordinates.Count < 2)
        return null;

    var longitude = coordinates[0];
    var latitude = coordinates[1];

    var confidence =
        feature.Properties?.MatchCode?.Confidence;

    var accuracy =
        feature.Properties?.Coordinates?.Accuracy;

    var isReliable =
        confidence is "exact" or "high"
        && accuracy is
            "rooftop" or
            "parcel" or
            "point";

    return new GeoLocation
    {
        Latitude = latitude,
        Longitude = longitude,
        Confidence = confidence,
        Accuracy = accuracy,
        IsReliable = isReliable
    };
}
}