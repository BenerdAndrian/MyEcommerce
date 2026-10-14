using Application.Common.Geocoding;
using Infrastructure.Geocoding.Preview;

public interface IAddressGeoCodingService
{
    // Geocode địa chỉ và lưu kết quả tạm (preview token) để user xác nhận khi lưu địa chỉ
    Task<AddressGeocodingPreviewDto> PreviewAsync(
        PreviewAddressDto address,
        CancellationToken cancellationToken = default);
     Task DeleteAsync(
        Guid token,
        CancellationToken cancellationToken = default);
     Task<GeocodingPreviewData?> GetAsync(
        Guid token,
        CancellationToken cancellationToken = default);
}