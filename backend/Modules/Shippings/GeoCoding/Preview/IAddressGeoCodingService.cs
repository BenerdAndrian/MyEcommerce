using Application.Common.Geocoding;
using Infrastructure.Geocoding.Preview;

public interface IAddressGeoCodingService
{
    Task<(GeoLocation? Location, Guid Token)> PreviewAsync(
        PreviewAddressDto address,
        CancellationToken cancellationToken = default);
     Task DeleteAsync(
        Guid token,
        CancellationToken cancellationToken = default);
     Task<GeocodingPreviewData?> GetAsync(
        Guid token,
        CancellationToken cancellationToken = default);
}