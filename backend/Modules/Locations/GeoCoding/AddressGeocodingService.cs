using Application.Common.Geocoding;
using Infrastructure.Geocoding.Preview;
using Microsoft.Extensions.Options;

public sealed class AddressGeocodingService : IAddressGeoCodingService
{
    private readonly GeoCodingProviderFactory _providerFactory;
    private readonly IGeocodingPreviewStore _previewStore;
    private readonly GeocodingOptions _options;

    public AddressGeocodingService(
        GeoCodingProviderFactory providerFactory,
        IGeocodingPreviewStore previewStore,
        IOptions<GeocodingOptions> options)
    {
        _providerFactory = providerFactory;
        _previewStore = previewStore;
        _options = options.Value;
    }

 public async Task<(GeoLocation? Location, Guid Token)> PreviewAsync(
    PreviewAddressDto address,
    CancellationToken cancellationToken = default)
{
    var geocodingAddress = await MapToGeoCodingAddressAsync(
        address,
        cancellationToken);

    var provider = _providerFactory.Get(
        _options.DefaultProvider);

    var location = await provider.GeocodeAsync(
        geocodingAddress,
        cancellationToken);

    var token = await _previewStore.CreateAsync(
        location,
        TimeSpan.FromMinutes(
            Math.Max(1, _options.PreviewExpirationMinutes)),
        cancellationToken);

    return (location, token);
}
    public Task<GeocodingPreviewData?> GetAsync(
        Guid token,
        CancellationToken cancellationToken = default)
    {
        return _previewStore.GetAsync(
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


private async Task<GeoCodingAddress> MapToGeoCodingAddressAsync(
    PreviewAddressDto address,
    CancellationToken cancellationToken)
{
    var country = await _countryRepository.GetByIdAsync(
        address.CountryId,
        cancellationToken);

    if (country == null)
        throw new KeyNotFoundException(
            $"Country '{address.CountryId}' not found.");

    var province = address.ProvinceId.HasValue
        ? await _provinceRepository.GetByIdAsync(
            address.ProvinceId.Value,
            cancellationToken)
        : null;

    var ward = address.WardId.HasValue
        ? await _wardRepository.GetByIdAsync(
            address.WardId.Value,
            cancellationToken)
        : null;

    return new GeoCodingAddress
    {
        CountryCode = country.Code,

        AddressNumber = address.AddressNumber,
        Street = address.Street,

        Ward = ward?.Name,

        City = address.City,

        Province = province?.Name,

        PostalCode = address.PostalCode
    };
}


}