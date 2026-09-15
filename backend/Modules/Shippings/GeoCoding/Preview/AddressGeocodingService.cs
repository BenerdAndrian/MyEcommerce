using Application.Addresses.DTOs;
using Application.Common.Geocoding;
using Domain.Enums;
using Microsoft.Extensions.Options;

namespace Infrastructure.Geocoding.Preview;

public sealed class AddressGeocodingService : IAddressGeoCodingService
{
    private readonly IGeocodingService _geocodingService;
    private readonly IGeocodingPreviewStore _previewStore;
    private readonly Mapbox.MapboxOptions _options;

    public AddressGeocodingService(
        IGeocodingService geocodingService,
        IGeocodingPreviewStore previewStore,
        IOptions<Mapbox.MapboxOptions> options)
    {
        _geocodingService = geocodingService;
        _previewStore = previewStore;
        _options = options.Value;
    }

    public async Task<(GeoLocation? Location, Guid Token)> PreviewAsync(
        PreviewAddressDto address,
        CancellationToken cancellationToken = default)
    {
        var location = await _geocodingService.GeocodeAsync(
            address,
            cancellationToken);

        var token = await _previewStore.CreateAsync(
            location,
            TimeSpan.FromMinutes(
                Math.Max(1, _options.PreviewExpirationMinutes)),
            cancellationToken);

        return (location, token);
    }

    public async Task<GeocodingPreviewData?> GetAsync(
        Guid token,
        CancellationToken cancellationToken = default)
    {
        return await _previewStore.GetAsync(
            token,
            cancellationToken);
    }

    public Task DeleteAsync(
        Guid token,
        CancellationToken cancellationToken = default)
    {
        return _previewStore.DeleteAsync(
            token,
            cancellationToken);
    }
}
 