using Application.Common.Geocoding;

public interface IGeoCodingProvider
{
    public string GeoCodingProviderCode{get;}
    Task<GeoLocation?> GeocodeAsync(
        GeoCodingAddress address,
        CancellationToken cancellationToken = default);
}