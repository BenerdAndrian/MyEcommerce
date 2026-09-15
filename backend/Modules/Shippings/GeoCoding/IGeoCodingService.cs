using Application.Common.Geocoding;

public interface IGeocodingService
{
    Task<GeoLocation?> GeocodeAsync(PreviewAddressDto address);
}