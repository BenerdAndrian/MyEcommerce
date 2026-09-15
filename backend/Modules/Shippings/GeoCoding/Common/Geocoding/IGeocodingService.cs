namespace Application.Common.Geocoding;

public interface IGeocodingService
{
    Task<GeoLocation?> GeocodeAsync(
        GeoCodingAddress address,
        CancellationToken cancellationToken = default);
}
