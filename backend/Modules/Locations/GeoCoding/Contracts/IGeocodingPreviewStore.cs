using Application.Common.Geocoding;
using Infrastructure.Geocoding.Preview;

public interface IGeocodingPreviewStore
{
    Task<Guid> CreateAsync(
        GeoLocation? location,
        TimeSpan expiry,
        CancellationToken cancellationToken = default);

    Task<GeocodingPreviewData?> GetAsync(
        Guid token,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(
        Guid token,
        CancellationToken cancellationToken = default);
}