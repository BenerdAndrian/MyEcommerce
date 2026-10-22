using Application.Common.Geocoding;
using Infrastructure.Geocoding.Preview;
using es;
using Microsoft.Extensions.Options;

public sealed class AddressGeocodingService : IAddressGeoCodingService
{
    private readonly GeoCodingProviderFactory _providerFactory;
    private readonly IGeocodingPreviewStore _previewStore;
    private readonly GeocodingOptions _options;
    private readonly IBaseRepository<Countries> _countryRepository;
    private readonly IProvinceRepository _provinceRepository;
    private readonly IWardRepository _wardRepository;
    private readonly ILogger<AddressGeocodingService> _logger;

    public AddressGeocodingService(
        GeoCodingProviderFactory providerFactory,
        IGeocodingPreviewStore previewStore,
        IOptions<GeocodingOptions> options,
        IBaseRepository<Countries> countryRepository,
        IProvinceRepository provinceRepository,
        IWardRepository wardRepository,
        ILogger<AddressGeocodingService> logger)
    {
        _logger = logger;
        _providerFactory = providerFactory;
        _previewStore = previewStore;
        _options = options.Value;
        _countryRepository = countryRepository;
        _provinceRepository = provinceRepository;
        _wardRepository = wardRepository;
    }

 public async Task<AddressGeocodingPreviewDto> PreviewAsync(
    PreviewAddressDto address,
    CancellationToken cancellationToken = default)
{
    var geocodingAddress = await MapToGeoCodingAddressAsync(
        address,
        cancellationToken);

    var location = await TryGeocodeAsync(geocodingAddress, cancellationToken);

    var token = await _previewStore.CreateAsync(
        location,
        TimeSpan.FromMinutes(
            Math.Max(1, _options.PreviewExpirationMinutes)),
        cancellationToken);

    return new AddressGeocodingPreviewDto
    {
        PreviewToken = token,
        Latitude = location?.Latitude,
        Longitude = location?.Longitude,
        Provider = location?.Provider,
        Confidence = location?.Confidence,
        Accuracy = location?.Accuracy,
        IsReliable = location?.IsReliable ?? false,
        // Không geocode được hoặc kết quả không đáng tin → user cần xác nhận vị trí
        NeedsConfirmation = location == null || !location.IsReliable
    };
}
    // Geocoding chỉ là gợi ý: provider lỗi / quá hạn / chưa cấu hình → không chặn khách lưu địa chỉ (trước đây 500);
    // trả "cần xác nhận" để khách tự chọn vị trí trên bản đồ (AddressInputService kiểm tọa độ khi lưu)
    private async Task<GeoLocation?> TryGeocodeAsync(GeoCodingAddress address, CancellationToken cancellationToken)
    {
        try
        {
            return await _providerFactory.Get(_options.DefaultProvider).GeocodeAsync(address, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException
                                   || ex is TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Geocoding provider {Provider} không trả kết quả; khách xác nhận vị trí thủ công.", _options.DefaultProvider);
            return null;
        }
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
        address.CountryId);

    if (country == null)
        throw new NotFoundException(
            $"Không tìm thấy quốc gia {address.CountryId}.");

    var province = address.ProvinceId.HasValue
        ? await _provinceRepository.GetByIdAsync(
            address.ProvinceId.Value)
        : null;

    var ward = address.WardId.HasValue
        ? await _wardRepository.GetByIdAsync(
            address.WardId.Value)
        : null;

    return new GeoCodingAddress
    {
        CountryCode = country.CountryCode,

        AddressNumber = address.AddressNumber,
        Street = address.Street,

        Ward = ward?.FullName,

        City = address.City,

        Province = province?.FullName,

        PostalCode = address.PostalCode
    };
}


}